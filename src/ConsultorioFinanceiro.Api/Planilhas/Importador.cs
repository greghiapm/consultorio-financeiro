using System.ComponentModel.DataAnnotations;
using ConsultorioFinanceiro.Api.Dados;
using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Api.Endpoints;
using ConsultorioFinanceiro.Contratos;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;

namespace ConsultorioFinanceiro.Api.Planilhas;

/// <summary>
/// Confere cada linha com as mesmas regras das telas. A prévia e a gravação passam por aqui, então o que é gravado é
/// o que foi mostrado. Nunca altera o que já existe.
/// </summary>
public sealed class Importador(FinanceiroDbContext db, Calendario calendario)
{
    /// <summary>Uma linha conferida e, se for nova, o que ela vai gravar.</summary>
    public sealed record LinhaConferida(LinhaDaPrevia Previa, Paciente? Paciente = null, SessaoImportada? Sessao = null);

    public sealed record SessaoImportada(Sessao Sessao, DateOnly? RecebidoEm, long Recebido, FormaDePagamento? Forma);

    public static PlanilhaResponse Ler(PlanilhaRequest pedido)
    {
        var aba = ArquivoExcel.Ler(pedido.Arquivo!, pedido.Aba);
        var titulos = pedido.LinhaDosTitulos ?? LeituraDePlanilha.AcharTitulos(pedido.Tipo, aba.Linhas.Select(l => (l.Numero, l.Celulas)));
        var linhaDosTitulos = aba.Linhas.FirstOrDefault(l => l.Numero == titulos)
            ?? throw new PlanilhaInvalidaException($"A linha {titulos} está vazia. Confira a linha dos títulos.");
        var dados = aba.Linhas.Where(l => l.Numero > titulos).ToList();

        var colunas = aba.Linhas.Where(l => l.Numero >= titulos).SelectMany(l => l.Celulas.Keys).Distinct().Order()
            .Select(n => new ColunaDaPlanilha(n,
                Cortar(LeituraDePlanilha.Texto(linhaDosTitulos.Celulas.GetValueOrDefault(n))),
                Cortar(LeituraDePlanilha.Texto(dados.Find(l => l.Celulas.ContainsKey(n))?.Celulas[n]))))
            .Take(100).ToList();
        return new(aba.Abas, aba.Nome, titulos, dados.Count, colunas, LeituraDePlanilha.Sugerir(pedido.Tipo, linhaDosTitulos.Celulas));

        static string Cortar(string texto) => texto.Length <= 60 ? texto : texto[..60] + "…";
    }

    public async Task<(List<LinhaConferida> Linhas, int Ignoradas)> ConferirAsync(PreviaRequest pedido, CancellationToken ct)
    {
        var aba = ArquivoExcel.Ler(pedido.Arquivo!, pedido.Aba);
        var obrigatorios = CamposDaImportacao.De(pedido.Tipo).Where(c => c.Obrigatorio).Select(c => c.Campo).ToList();
        var preenchidas = aba.Linhas.Where(l => l.Numero > pedido.LinhaDosTitulos).Select(l => new LinhaEmLeitura(l, pedido.Tipo, pedido.Colunas)).ToList();
        // linhas de total, rodapés e comentários não têm nenhum dos campos obrigatórios
        var linhas = preenchidas.FindAll(l => obrigatorios.Exists(c => !EhTotal(l.Celula(c))));
        if (linhas.Count > PlanilhaRequest.MaximoDeLinhas)
            throw new PlanilhaInvalidaException(ArquivoExcel.LinhasDemais);

        var conferidas = pedido.Tipo == TipoDeImportacao.Pacientes ? await PacientesAsync(linhas, ct) : await SessoesAsync(linhas, ct);
        return (conferidas, preenchidas.Count - linhas.Count);

        static bool EhTotal(object? celula) => LeituraDePlanilha.Vazia(celula)
            || LeituraDePlanilha.Normalizar(LeituraDePlanilha.Texto(celula)).Split(' ', ':')[0] is "total" or "totais" or "subtotal";
    }

    /// <summary>Grava tudo o que é novo de uma vez. Quem chama abre e confirma a transação.</summary>
    /// <returns>Quantos recebimentos foram criados.</returns>
    public async Task<int> GravarAsync(IReadOnlyCollection<LinhaConferida> linhas, CancellationToken ct)
    {
        db.Pacientes.AddRange(linhas.Select(l => l.Paciente).OfType<Paciente>());
        var sessoes = linhas.Select(l => l.Sessao).OfType<SessaoImportada>().ToList();
        db.Sessoes.AddRange(sessoes.Select(s => s.Sessao));

        // o que foi pago no mesmo dia, do mesmo jeito e por quem é o mesmo pagador entra como um depósito só
        var recebimentos = sessoes.Where(s => s.RecebidoEm is not null)
            .GroupBy(s => new
            {
                Data = s.RecebidoEm!.Value,
                s.Forma,
                s.Sessao.ConvenioId,
                PacienteId = s.Sessao.ConvenioId is null ? s.Sessao.PacienteId : (int?)null,
            })
            .Select(g =>
            {
                var recebimento = new Recebimento
                {
                    Data = g.Key.Data,
                    Forma = g.Key.Forma,
                    ConvenioId = g.Key.ConvenioId,
                    PacienteId = g.Key.PacienteId,
                    ValorCentavos = g.Sum(s => s.Recebido),
                };
                recebimento.Alocacoes.AddRange(g.Select(s => new Alocacao { Cobranca = s.Sessao.Cobranca, ValorCentavos = s.Recebido }));
                return recebimento;
            }).ToList();
        db.Recebimentos.AddRange(recebimentos);
        await db.SaveChangesAsync(ct);
        return recebimentos.Count;
    }

    private async Task<List<LinhaConferida>> PacientesAsync(List<LinhaEmLeitura> linhas, CancellationToken ct)
    {
        var cadastrados = (await db.Pacientes.Select(p => p.NomeBusca).ToListAsync(ct)).Select(LeituraDePlanilha.Normalizar).ToHashSet();
        // paciente novo só entra em convênio ativo
        var convenios = await db.Convenios.AsNoTracking().Where(c => c.Ativo).ToListAsync(ct);
        var naPlanilha = new Dictionary<string, int>();
        return linhas.ConvertAll(linha =>
        {
            var nome = string.Join(' ', linha.Texto(CampoDaPlanilha.Paciente).Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
            var chave = LeituraDePlanilha.Normalizar(nome);
            if (chave.Length > 0)
            {
                if (cadastrados.Contains(chave))
                    return linha.Repetida(nome, "Já cadastrado. O cadastro atual não muda.");
                if (!naPlanilha.TryAdd(chave, linha.Numero))
                    return linha.Repetida(nome, $"Mesmo nome da linha {naPlanilha[chave]}, que é a que vale.");
            }

            var contratoData = linha.Data(CampoDaPlanilha.ContratoData);
            var modalidade = linha.Modalidade(convenios);
            var pedido = new PacienteRequest
            {
                Nome = nome,
                Contato = linha.Texto(CampoDaPlanilha.Contato),
                Modalidade = modalidade?.Modalidade,
                ConvenioId = modalidade?.Convenio?.Id,
                ValorCentavos = linha.Centavos(CampoDaPlanilha.Valor),
                Forma = linha.Ler(CampoDaPlanilha.Forma, LeituraDePlanilha.LerForma),
                Periodicidade = linha.Ler(CampoDaPlanilha.Periodicidade, LeituraDePlanilha.LerPeriodicidade),
                DiaVencimento = linha.Ler(CampoDaPlanilha.DiaVencimento, LeituraDePlanilha.Dia),
                ContratoAssinado = linha.Ler(CampoDaPlanilha.ContratoAssinado, LeituraDePlanilha.SimOuNao) ?? contratoData is not null,
                ContratoData = contratoData,
                Observacoes = linha.Texto(CampoDaPlanilha.Observacoes),
            };
            var ativo = linha.Ler(CampoDaPlanilha.Ativo, LeituraDePlanilha.Ativo) ?? true;
            if (linha.Erros.Count == 0) // com erro de leitura, estas mensagens só repetiriam o problema
                linha.Validar(pedido, PacientesEndpoints.ContratoNoFuturo(pedido, calendario));
            if (linha.Erros.Count > 0)
                return linha.ComErro(nome);

            var paciente = new Paciente { Nome = "", NomeBusca = "", Ativo = ativo };
            PacientesEndpoints.Preencher(paciente, pedido);
            return new(linha.Nova(nome, Juntar(Formatos.NomeDaModalidade(paciente.Modalidade, modalidade?.Convenio?.Nome),
                paciente.ValorCentavos is { } valor ? Formatos.Moeda(valor) : null, paciente.Contato,
                paciente.Forma is { } forma ? Formatos.Nome(forma) : null,
                paciente.Periodicidade is { } periodicidade ? Formatos.Nome(periodicidade).ToLowerInvariant() : null,
                paciente.DiaVencimento is { } dia ? $"vence dia {dia}" : null,
                paciente.ContratoAssinado ? "contrato assinado" : "sem contrato", ativo ? null : "inativo")), paciente);
        });
    }

    private async Task<List<LinhaConferida>> SessoesAsync(List<LinhaEmLeitura> linhas, CancellationToken ct)
    {
        var pacientes = (await db.Pacientes.AsNoTracking().ToListAsync(ct)).ToLookup(p => LeituraDePlanilha.Normalizar(p.NomeBusca));
        var registradas = (await db.Sessoes.Select(s => new { s.PacienteId, s.Data }).ToListAsync(ct)).Select(s => (s.PacienteId, s.Data)).ToHashSet();
        var regras = (await db.Regras.AsNoTracking().ToListAsync(ct)).ToLookup(r => r.TipoId);
        // sessões antigas podem ser de convênio que já saiu de uso
        var convenios = await db.Convenios.AsNoTracking().Include(c => c.Tipos).ToListAsync(ct);
        var naPlanilha = new Dictionary<(int, DateOnly), int>();

        return linhas.ConvertAll(linha =>
        {
            var nome = linha.Texto(CampoDaPlanilha.Paciente);
            var data = linha.Data(CampoDaPlanilha.Data);
            var modalidadeLida = linha.Modalidade(convenios);
            var paciente = AcharPaciente(linha, nome, modalidadeLida, pacientes);
            if (paciente is not null && data is { } dia)
            {
                if (registradas.Contains((paciente.Id, dia)))
                    return linha.Repetida(paciente.Nome, $"A sessão de {Formatos.Data(dia)} já está registrada e não muda.");
                if (!naPlanilha.TryAdd((paciente.Id, dia), linha.Numero))
                    return linha.Repetida(paciente.Nome, $"Mesmo paciente e mesma data da linha {naPlanilha[(paciente.Id, dia)]}. Se foram duas sessões no dia, registre a segunda em Sessões.");
            }

            var modalidade = modalidadeLida?.Modalidade ?? paciente?.Modalidade;
            var doConvenio = modalidadeLida is { } lida ? lida.Convenio : convenios.Find(c => c.Id == paciente?.ConvenioId);
            var convenio = modalidade?.EhConvenio() == true;
            var tiposDoConvenio = convenio ? doConvenio?.Tipos ?? [] : [];
            // é comum a planilha trazer o tipo junto da modalidade, como "CABEFI inicial"
            var tipo = linha.Tipo(tiposDoConvenio, exigir: convenio)
                ?? LeituraDePlanilha.LerTipo(linha.Celula(CampoDaPlanilha.Modalidade), tiposDoConvenio);
            var situacao = linha.Ler(CampoDaPlanilha.Situacao, LeituraDePlanilha.LerSituacao) ?? SituacaoDaSessao.Presenca;
            var guia = linha.Ler(CampoDaPlanilha.Guia, LeituraDePlanilha.LerGuia);
            var valor = linha.Centavos(CampoDaPlanilha.Valor);
            var recebidoEm = linha.Data(CampoDaPlanilha.RecebidoEm);
            var valorRecebido = linha.Centavos(CampoDaPlanilha.ValorRecebido);
            var forma = linha.Ler(CampoDaPlanilha.Forma, LeituraDePlanilha.LerForma);
            if (convenio && doConvenio is null && paciente is not null)
                linha.Erros.Add("O paciente é de convênio, mas o convênio não foi encontrado. Confira o cadastro do paciente.");
            else if (convenio && tipo is null && linha.Celula(CampoDaPlanilha.Tipo) is null && doConvenio is not null)
                linha.Erros.Add($"Falta o tipo de atendimento do {doConvenio.Nome}: {string.Join(" ou ", doConvenio.Tipos.Select(t => t.Nome.ToLowerInvariant()))}. Pode vir em uma coluna própria ou junto da modalidade.");
            if (paciente is null || modalidade is null || linha.Erros.Count > 0)
                return linha.ComErro(nome);

            var pedido = new SessaoRequest { PacienteId = paciente.Id, Data = data, Situacao = situacao, TipoId = convenio ? tipo?.Id : null, ValorCentavos = valor };
            linha.Validar(pedido, data is null ? null : SessoesEndpoints.Conferir(pedido, modalidade.Value, tiposDoConvenio.ConvertAll(t => t.Id), calendario));
            if (linha.Erros.Count > 0)
                return linha.ComErro(nome);

            var sessao = new Sessao
            {
                PacienteId = paciente.Id, Modalidade = modalidade.Value, ConvenioId = convenio ? doConvenio!.Id : null,
                Data = data!.Value, TipoId = pedido.TipoId, Guia = guia,
            };
            var percentual = 0L;
            var padrao = paciente.Modalidade == sessao.Modalidade && paciente.ConvenioId == sessao.ConvenioId ? paciente.ValorCentavos : null;
            if (convenio)
            {
                var regra = Vigencia.Em(sessao.Data, regras[sessao.TipoId!.Value], r => r.VigenteDesde)!;
                (padrao, percentual) = (regra.BrutoCentavos, regra.Percentual);
            }
            var geraValor = RegrasDeSessao.GeraValor(sessao.Modalidade, situacao);
            if (valor is null || (valor == 0 && !geraValor)) // a falta costuma vir zerada; o valor cheio serve para corrigir depois
            {
                if (padrao is null && geraValor)
                    linha.Erros.Add("Informe o valor: o cadastro do paciente não tem um para esta modalidade.");
                valor = padrao ?? 0;
            }
            else if (!RegrasDeSessao.TemValorPorSessao(sessao.Modalidade))
            {
                if (valor > 0)
                    linha.Avisos.Add("O valor não será usado: a avaliação é cobrada por entrada e parcelas.");
                valor = 0;
            }
            else if (convenio && geraValor && valor != padrao)
            {
                linha.Avisos.Add($"Valor diferente da tabela, que é {Formatos.Moeda(padrao!.Value)}. Vale o da planilha.");
            }
            sessao.Definir(situacao, valor.Value, percentual);
            if (guia is not null && sessao.Guia != guia)
                linha.Erros.Add($"A guia “{Formatos.Nome(guia.Value).ToLowerInvariant()}” não combina com esta sessão.");
            if (sessao.LiquidoCentavos > 0)
                sessao.Cobranca = Cobranca.DaSessao(sessao, paciente, doConvenio?.DiaVencimento);

            var recebido = ConferirRecebimento(linha, sessao, recebidoEm, valorRecebido);
            if (linha.Erros.Count > 0)
                return linha.ComErro(nome);
            return new(linha.Nova(paciente.Nome, Juntar(Formatos.Data(sessao.Data),
                Formatos.NomeDaModalidade(sessao.Modalidade, doConvenio?.Nome) + (tipo is not null ? $", {tipo.Nome.ToLowerInvariant()}" : ""),
                Formatos.Nome(situacao), $"líquido {Formatos.Moeda(sessao.LiquidoCentavos)}",
                recebido > 0 ? $"recebido {Formatos.Moeda(recebido)} em {Formatos.Data(recebidoEm!.Value)}" : null)),
                Sessao: new(sessao, recebido > 0 ? recebidoEm : null, recebido, forma));
        });
    }

    private static Paciente? AcharPaciente(
        LinhaEmLeitura linha, string nome, (Modalidade Modalidade, Convenio? Convenio)? modalidade, ILookup<string, Paciente> pacientes)
    {
        if (nome.Length == 0)
        {
            linha.Erros.Add("Informe o paciente.");
            return null;
        }
        var achados = pacientes[LeituraDePlanilha.Normalizar(nome)].ToList();
        if (achados.Count > 1 && modalidade is { } lida)
            achados = achados.FindAll(p => p.Modalidade == lida.Modalidade && p.ConvenioId == lida.Convenio?.Id);
        if (achados.Count == 1)
            return achados[0];
        linha.Erros.Add(achados.Count == 0
            ? "Paciente não cadastrado. Confira o nome ou importe os pacientes antes."
            : "Há mais de um paciente com este nome. Registre esta sessão na tela Sessões.");
        return null;
    }

    /// <returns>Quanto foi recebido por esta sessão, em centavos.</returns>
    private long ConferirRecebimento(LinhaEmLeitura linha, Sessao sessao, DateOnly? em, long? valor)
    {
        if (em is null)
        {
            if (valor > 0)
                linha.Erros.Add("Informe a data em que o valor foi recebido.");
            return 0;
        }
        var recebido = valor ?? sessao.LiquidoCentavos;
        if (em > calendario.Hoje)
            linha.Erros.Add("A data do recebimento não pode ser no futuro.");
        else if (em < CobrancasEndpoints.PrimeiraData)
            linha.Erros.Add("Confira o ano da data do recebimento.");
        else if (sessao.LiquidoCentavos == 0)
            linha.Erros.Add(RegrasDeSessao.TemValorPorSessao(sessao.Modalidade)
                ? "Esta sessão não gera valor, então não pode ter recebimento."
                : "A avaliação é cobrada por entrada e parcelas. Registre o recebimento na tela Receber.");
        else if (recebido == 0)
            linha.Erros.Add("O valor recebido precisa ser maior que zero.");
        else if (recebido > sessao.LiquidoCentavos)
            linha.Erros.Add($"O valor recebido passa do líquido da sessão, que é {Formatos.Moeda(sessao.LiquidoCentavos)}.");
        return recebido;
    }

    private static string Juntar(params string?[] partes) => string.Join(" · ", partes.Where(p => !string.IsNullOrEmpty(p)));

    /// <summary>Uma linha sendo lida: acumula os erros para mostrar todos de uma vez.</summary>
    private sealed class LinhaEmLeitura(LinhaLida linha, TipoDeImportacao tipo, IReadOnlyDictionary<CampoDaPlanilha, int> colunas)
    {
        public int Numero => linha.Numero;
        public List<string> Erros { get; } = [];
        public List<string> Avisos { get; } = [];

        public object? Celula(CampoDaPlanilha campo) =>
            colunas.TryGetValue(campo, out var coluna) && linha.Celulas.GetValueOrDefault(coluna) is { } celula && !LeituraDePlanilha.Vazia(celula) ? celula : null;

        public string Texto(CampoDaPlanilha campo) => LeituraDePlanilha.Texto(Celula(campo));

        public DateOnly? Data(CampoDaPlanilha campo) => Ler(campo, LeituraDePlanilha.Data, "Use uma data, como 31/01/2026.");

        public long? Centavos(CampoDaPlanilha campo) => Ler(campo, LeituraDePlanilha.Centavos, "Use um número, como 150,00.");

        /// <summary>Vazia fica sem valor; preenchida e não reconhecida é erro, nunca um palpite.</summary>
        public T? Ler<T>(CampoDaPlanilha campo, Func<object?, T?> ler, string? ajuda = null, bool exigir = true) where T : struct
        {
            if (Celula(campo) is not { } celula)
                return null;
            var valor = ler(celula);
            if (valor is null && exigir)
            {
                var definicao = CamposDaImportacao.De(tipo).First(c => c.Campo == campo);
                Erros.Add($"{definicao.Nome}: “{Curto(LeituraDePlanilha.Texto(celula))}” não foi reconhecido. {ajuda ?? definicao.Ajuda}".TrimEnd());
            }
            return valor;
        }

        /// <summary>A modalidade da linha, com o convênio quando for um. Preenchida e não reconhecida é erro.</summary>
        public (Modalidade Modalidade, Convenio? Convenio)? Modalidade(IReadOnlyCollection<Convenio> convenios)
        {
            if (Celula(CampoDaPlanilha.Modalidade) is not { } celula)
                return null;
            var lida = LeituraDePlanilha.LerModalidade(celula, convenios);
            if (lida is null)
                NaoReconhecido(CampoDaPlanilha.Modalidade, celula);
            return lida;
        }

        public TipoDoConvenio? Tipo(IReadOnlyCollection<TipoDoConvenio> tipos, bool exigir)
        {
            if (Celula(CampoDaPlanilha.Tipo) is not { } celula)
                return null;
            var lido = LeituraDePlanilha.LerTipo(celula, tipos);
            if (lido is null && exigir)
                NaoReconhecido(CampoDaPlanilha.Tipo, celula, tipos.Count == 0 ? null
                    : $"Os tipos deste convênio são: {string.Join(", ", tipos.Select(t => t.Nome.ToLowerInvariant()))}.");
            return lido;
        }

        private void NaoReconhecido(CampoDaPlanilha campo, object celula, string? ajuda = null)
        {
            var definicao = CamposDaImportacao.De(tipo).First(c => c.Campo == campo);
            Erros.Add($"{definicao.Nome}: “{Curto(LeituraDePlanilha.Texto(celula))}” não foi reconhecido. {ajuda ?? definicao.Ajuda}".TrimEnd());
        }

        public void Validar(object pedido, ValidationProblem? regra)
        {
            var resultados = new List<ValidationResult>();
            Validator.TryValidateObject(pedido, new(pedido), resultados, validateAllProperties: true);
            Erros.AddRange(resultados.Select(r => r.ErrorMessage!));
            if (regra is not null)
                Erros.AddRange(regra.ProblemDetails.Errors.Values.SelectMany(e => e));
        }

        public LinhaDaPrevia Nova(string titulo, string detalhe) => new(Numero, SituacaoDaLinha.Nova, titulo, detalhe, Avisos);

        public LinhaConferida Repetida(string titulo, string motivo) => new(new(Numero, SituacaoDaLinha.Repetida, titulo, "", [motivo]));

        public LinhaConferida ComErro(string titulo) => new(new(Numero, SituacaoDaLinha.ComErro, titulo.Length == 0 ? "Sem nome" : Curto(titulo), "", Erros));

        private static string Curto(string texto) => texto.Length <= 60 ? texto : texto[..60] + "…";
    }
}
