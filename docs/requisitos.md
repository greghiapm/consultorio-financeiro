# O que foi pedido e onde está

Cada item da lista da cliente, com a tela em que aparece. "Conferido" quer dizer percorrido com o sistema rodando, como
descrito em [homologacao.md](homologacao.md).

## Cadastro de pacientes

| Item | Tela | Situação |
| --- | --- | --- |
| Identificação | Pacientes > cadastro | Conferido |
| Modalidade: particular, avaliação, CABEFI, Hospitalar ou social | Pacientes > cadastro | Conferido |
| Valor individual | Pacientes > cadastro. No convênio, vem da tela Valores | Conferido |
| Forma, periodicidade e dia de vencimento | Pacientes > cadastro | Conferido |
| Contrato assinado, com data | Pacientes > cadastro | Conferido |
| Ativo ou inativo, sem apagar o histórico | Pacientes > cadastro | Conferido |
| Observações administrativas, com o aviso sobre informações clínicas | Pacientes > cadastro | Conferido |
| Busca por nome e filtros por modalidade e situação | Pacientes | Conferido |

## Controle de sessões

| Item | Tela | Situação |
| --- | --- | --- |
| Data e paciente já cadastrado | Registrar sessão | Conferido |
| Presença, falta cobrada, falta abonada ou cancelamento | Registrar sessão | Conferido |
| Guias: retida por falta, entregue ou faturada | Sessões | Conferido |
| Valor bruto e líquido automáticos | Registrar sessão e Sessões | Conferido |
| Lançamento rápido no celular | Início > Registrar sessão, em 3 toques | Conferido |
| Valores iniciais dos convênios, editáveis | Valores | Conferido |
| Reajuste não altera registros antigos | Valores | Conferido |

## Controle de recebimentos

| Item | Tela | Situação |
| --- | --- | --- |
| Pagamento individual ou agrupado por convênio | Receber > Registrar recebimento | Conferido |
| Integral, parcial, antecipado ou pendente | Receber | Conferido |
| Mês de competência separado da data do recebimento | Receber > cobrança e recebimento | Conferido |
| Avaliação: entrada, parcelas, saldo e vencimentos próprios | Pacientes > cadastro > Entrada e parcelas | Conferido |
| Valores em atraso | Início e Receber | Conferido |
| Atendimento de um mês recebido no seguinte, com exceções | Regra de vencimento, que pode ser mudada em cada cobrança | Conferido |

## Painel financeiro

| Item | Tela | Situação |
| --- | --- | --- |
| Bruto produzido e líquido após descontos | Início | Conferido |
| Previsão de recebimentos por mês | Início | Conferido |
| Recebido, pendente e em atraso | Início | Conferido |
| Quantidade de atendimentos | Início | Conferido |
| Faturamento por modalidade | Início | Conferido |
| Histórico mensal e anual, com filtros e gráficos | Início | Conferido |

## Características gerais

| Item | Tela | Situação |
| --- | --- | --- |
| Interface simples, no celular e no computador | Todas, em 375 px e 1280 px | Conferido no Chromium. Falta em aparelhos reais |
| Cores por modalidade, sempre com o nome ao lado | Todas | Conferido |
| Milhares de registros por ano, por vários anos | 5 anos com 15.000 sessões | Conferido |
| Importação de planilhas do Excel | Conta > Importar ou exportar | Conferido com planilhas fictícias. Falta a planilha real da cliente |
| Exportação para o Excel | Conta > Importar ou exportar | Conferido no openpyxl. Falta abrir no Microsoft Excel |
| Login e senha | Entrada e Conta | Conferido |
| Backups | Conta > Backup | Conferido, com restauração |
| Segurança e LGPD | Cadastro > Dados deste paciente, e [README](../README.md#segurança) | Medidas técnicas prontas. Contratos, termo ao paciente e orientação jurídica ficam com a cliente |
| Autonomia para editar valores e configurações | Valores | Conferido |
