using ConsultorioFinanceiro.Api.Dominio;
using ConsultorioFinanceiro.Contratos;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Diagnostics;

namespace ConsultorioFinanceiro.Api.Dados;

/// <summary>
/// Anota as mudanças no mesmo salvamento que as grava: ou ficam as duas, ou nenhuma. Só vê o que passa por
/// <c>SaveChanges</c>, então não use <c>ExecuteDelete</c> nem <c>ExecuteUpdate</c> nestas tabelas.
/// </summary>
public sealed class RegistroDeAlteracoes(TimeProvider relogio) : SaveChangesInterceptor
{
    public override ValueTask<InterceptionResult<int>> SavingChangesAsync(
        DbContextEventData evento, InterceptionResult<int> resultado, CancellationToken ct = default)
    {
        if (evento.Context is { } db)
        {
            db.ChangeTracker.DetectChanges();
            var agora = relogio.GetUtcNow().UtcDateTime;
            var alteracoes = db.ChangeTracker.Entries().ToList().SelectMany(Anotar).ToList();
            alteracoes.ForEach(a => a.OcorridaEmUtc = agora);
            db.AddRange(alteracoes);
        }
        return base.SavingChangesAsync(evento, resultado, ct);
    }

    private static IEnumerable<Alteracao> Anotar(EntityEntry entrada) => entrada switch
    {
        { Entity: RegraDeValor r, State: EntityState.Added or EntityState.Deleted } =>
        [
            Nova(AssuntoDaAlteracao.ValorDeConvenio, entrada.State == EntityState.Added ? AcaoDaAlteracao.Criacao : AcaoDaAlteracao.Exclusao, null, null,
                $"Reajuste de {Formatos.Nome(r.Modalidade)}, {Formatos.Nome(r.Tipo).ToLowerInvariant()}",
                $"{Formatos.Moeda(r.BrutoCentavos)}, desconto de {Formatos.Percentual(r.Percentual)}, desde {Formatos.Data(r.VigenteDesde)}"),
        ],
        { Entity: VencimentoDeConvenio v, State: EntityState.Added } =>
        [
            new()
            {
                Assunto = AssuntoDaAlteracao.VencimentoDeConvenio, Acao = AcaoDaAlteracao.Alteracao,
                Campo = $"Dia de vencimento do {Formatos.Nome(v.Convenio)}", De = Dia(null), Para = Dia(v.Dia),
            },
        ],
        { Entity: VencimentoDeConvenio v, State: EntityState.Modified } => Mudancas(entrada, AssuntoDaAlteracao.VencimentoDeConvenio, null, null,
            (nameof(v.Dia), $"Dia de vencimento do {Formatos.Nome(v.Convenio)}", d => Dia((int?)d))),
        { Entity: Paciente p, State: EntityState.Modified } => Mudancas(entrada, AssuntoDaAlteracao.Paciente, p.Id, p.Id,
            (nameof(p.ValorCentavos), "Valor do atendimento", Moeda),
            (nameof(p.Modalidade), "Modalidade", m => Formatos.Nome((Modalidade)m!)),
            (nameof(p.DiaVencimento), "Dia de vencimento", d => d?.ToString() ?? "nenhum"),
            (nameof(p.Periodicidade), "Periodicidade", o => o is Periodicidade periodo ? Formatos.Nome(periodo) : "nenhuma")),
        { Entity: Sessao s, State: EntityState.Modified } => Mudancas(entrada, AssuntoDaAlteracao.Sessao, s.Id, s.PacienteId,
            (nameof(s.Data), "Data da sessão", Data),
            (nameof(s.Tipo), "Tipo de atendimento", t => t is TipoDeAtendimento tipo ? Formatos.Nome(tipo) : "nenhum"),
            (nameof(s.Situacao), "Situação", x => Formatos.Nome((SituacaoDaSessao)x!)),
            (nameof(s.BrutoCentavos), "Valor bruto", Moeda),
            (nameof(s.LiquidoCentavos), "Valor líquido", Moeda)),
        { Entity: Sessao s, State: EntityState.Deleted } =>
        [
            Nova(AssuntoDaAlteracao.Sessao, AcaoDaAlteracao.Exclusao, s.Id, s.PacienteId, "Sessão",
                $"{Formatos.Data(s.Data)}, {Formatos.Nome(s.Situacao).ToLowerInvariant()}, líquido de {Formatos.Moeda(s.LiquidoCentavos)}"),
        ],
        // o valor da cobrança de uma sessão acompanha a sessão, que já foi anotada
        { Entity: Cobranca c, State: EntityState.Modified } => Mudancas(entrada, AssuntoDaAlteracao.Cobranca, c.Id, c.PacienteId,
        [
            (nameof(c.Vencimento), "Vencimento", Data),
            .. c.AvaliacaoId is null ? [] : new (string, string, Func<object?, string>)[] { (nameof(c.ValorCentavos), "Valor da parcela", Moeda) },
        ]),
        { Entity: Cobranca { AvaliacaoId: not null } c, State: EntityState.Deleted } =>
        [
            Nova(AssuntoDaAlteracao.Cobranca, AcaoDaAlteracao.Exclusao, c.Id, c.PacienteId, c.Parcela == 0 ? "Entrada da avaliação" : $"Parcela {c.Parcela} da avaliação",
                $"{Formatos.Moeda(c.ValorCentavos)}, vencimento em {Formatos.Data(c.Vencimento)}"),
        ],
        { Entity: Avaliacao a, State: EntityState.Modified } => Mudancas(entrada, AssuntoDaAlteracao.Avaliacao, a.Id, a.PacienteId,
            (nameof(a.ValorCentavos), "Valor contratado", Moeda)),
        { Entity: Avaliacao a, State: EntityState.Deleted } =>
            [Nova(AssuntoDaAlteracao.Avaliacao, AcaoDaAlteracao.Exclusao, a.Id, a.PacienteId, "Avaliação", $"valor contratado de {Formatos.Moeda(a.ValorCentavos)}")],
        { Entity: Recebimento r, State: EntityState.Deleted } =>
        [
            Nova(AssuntoDaAlteracao.Recebimento, AcaoDaAlteracao.Exclusao, r.Id, r.PacienteId, "Recebimento" + (r.Convenio is { } convenio ? $" do {Formatos.Nome(convenio)}" : ""),
                $"{Formatos.Moeda(r.ValorCentavos)} em {Formatos.Data(r.Data)}"),
        ],
        // com o recebimento inteiro excluído, a linha dele já diz tudo
        { Entity: Alocacao { Recebimento: { } r } a, State: EntityState.Deleted } when entrada.Context.Entry(r).State != EntityState.Deleted =>
        [
            Nova(AssuntoDaAlteracao.Recebimento, AcaoDaAlteracao.Exclusao, r.Id, a.Cobranca?.PacienteId ?? r.PacienteId, "Pagamento retirado de uma cobrança",
                $"{Formatos.Moeda(a.ValorCentavos)}, recebido em {Formatos.Data(r.Data)}"),
        ],
        { Entity: Alocacao { Recebimento: { } r } a, State: EntityState.Modified } => Mudancas(entrada, AssuntoDaAlteracao.Recebimento, r.Id, a.Cobranca?.PacienteId ?? r.PacienteId,
            (nameof(a.ValorCentavos), "Valor aplicado em uma cobrança", Moeda)),
        _ => [],
    };

    private static Alteracao Nova(AssuntoDaAlteracao assunto, AcaoDaAlteracao acao, int? registro, int? paciente, string campo, string resumo) => new()
    {
        Assunto = assunto,
        Acao = acao,
        RegistroId = registro,
        PacienteId = paciente,
        Campo = campo,
        De = acao == AcaoDaAlteracao.Exclusao ? resumo : null,
        Para = acao == AcaoDaAlteracao.Criacao ? resumo : null,
    };

    private static IEnumerable<Alteracao> Mudancas(EntityEntry entrada, AssuntoDaAlteracao assunto, int? registro, int? paciente,
        params (string Propriedade, string Nome, Func<object?, string> Mostrar)[] campos) =>
        from campo in campos
        let propriedade = entrada.Property(campo.Propriedade)
        where propriedade.IsModified && !Equals(propriedade.OriginalValue, propriedade.CurrentValue)
        select new Alteracao
        {
            Assunto = assunto,
            Acao = AcaoDaAlteracao.Alteracao,
            RegistroId = registro,
            PacienteId = paciente,
            Campo = campo.Nome,
            De = campo.Mostrar(propriedade.OriginalValue),
            Para = campo.Mostrar(propriedade.CurrentValue),
        };

    private static string Moeda(object? centavos) => centavos is long valor ? Formatos.Moeda(valor) : "nenhum";
    private static string Data(object? data) => Formatos.Data((DateOnly)data!);
    private static string Dia(int? dia) => dia is null ? "último dia do mês" : $"dia {dia}";
}
