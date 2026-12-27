# Publicação, backup e restauração

Hospedagem: [Render](https://render.com), com disco persistente e HTTPS. Cópia externa: [Cloudflare
R2](https://developers.cloudflare.com/r2/). Endereço: `financeiro.greghi.dev`. O plano gratuito do Render não serve: ele
apaga os dados ao reiniciar.

Custo conferido em 27/12/2026, sem impostos: US$ 7 do servidor de 512 MB mais US$ 0,25 do disco de 1 GB, por mês. O R2 não
cobra os primeiros 10 GB, e 30 cópias deste banco ficam muito abaixo disso.

## 1. Armazenamento externo (Cloudflare R2)

1. No painel da Cloudflare, em **R2**, crie um bucket privado chamado `consultorio-backup`. Não ligue o acesso público.
2. Em **Settings** do bucket, crie duas regras:
   - **Bucket lock** de 30 dias: ninguém apaga nem troca uma cópia antes disso, nem com a chave do sistema;
   - **Lifecycle** que apaga objetos com mais de 31 dias.
3. Em **R2 > Manage API Tokens**, crie um token *Object Read & Write* restrito a esse bucket.
4. Guarde o *Access Key ID*, o *Secret Access Key* e o endereço S3 da conta. O segredo aparece uma única vez.

## 2. Servidor (Render)

O arquivo [`render.yaml`](../render.yaml) descreve o serviço. No Render, **New > Blueprint** e escolha este repositório. Ele
pede os valores que não ficam no código:

| Campo | O que colocar |
| --- | --- |
| `Acesso__UsuarioInicial` | o nome de usuário |
| `Acesso__SenhaInicial` | uma senha provisória, de 15 a 128 caracteres |
| `Backup__Externo__Endereco` | `https://ID_DA_CONTA.r2.cloudflarestorage.com/consultorio-backup` |
| `Backup__Externo__Id` e `Backup__Externo__Segredo` | o par de chaves do R2 |

Todos podem ficar vazios na criação e ser preenchidos depois em **Environment**. Sem os três últimos o sistema funciona, mas só com as cópias no próprio disco, o que não basta para uso real.

`Backup__Chave` é gerada pelo Render. **Copie-a para um gerenciador de senhas assim que o serviço nascer**: sem ela, as cópias
externas não abrem, e ninguém consegue recuperá-la.

Se o painel mostrar um endereço `onrender.com`, ele fica desligado: a entrada é só pelo endereço próprio.

O serviço só é atualizado quando todos os testes do GitHub passam. Cada atualização tira o sistema do ar por alguns segundos.

## 3. Endereço

1. No Render, em **Settings > Custom Domains**, copie o destino indicado para `financeiro.greghi.dev`.
2. Na Cloudflare, no domínio `greghi.dev`, crie um registro **CNAME** `financeiro` com esse destino e a nuvem **cinza** (*DNS
   only*).
3. Em **SSL/TLS** da Cloudflare, use o modo **Full**. Volte ao Render e verifique o domínio. O certificado HTTPS é emitido e renovado por ele.

As passkeys ficam presas ao endereço. Se ele mudar, entre com a senha e cadastre outras.

## 4. Primeiro acesso

1. Abra o endereço, entre com a senha provisória e defina a definitiva.
2. Em **Conta**, cadastre uma passkey no celular e outra no computador.
3. Em **Conta > Backup**, confira se a última cópia e o último envio externo são de hoje.
4. No Render, apague `Acesso__SenhaInicial`: ela não é mais usada.
5. Faça uma restauração de ensaio (abaixo) antes de cadastrar pacientes de verdade.

## Backup

- Uma cópia por dia, feita com o sistema em uso (`VACUUM INTO`), conferida e guardada em `/data/backups`. Ficam as 30 últimas.
  O sistema confere de hora em hora se falta a de hoje, então uma reinicialização não pula o dia
- Em seguida a cópia é compactada, criptografada (AES-256-GCM) e enviada ao R2. Se falhar, tenta de novo a cada hora e avisa na
  tela **Conta**
- Em **Conta > Backup > Baixar uma cópia agora** sai uma cópia do momento. Ela não é criptografada: guarde-a com cuidado
- O Render também tira uma foto diária do disco e a guarda por 7 dias. É uma proteção a mais, não a principal

Qualquer serviço compatível com S3 serve no lugar do R2: basta trocar as variáveis `Backup__Externo__*`.

## Restauração

No Render, abra **Shell** no serviço (em outro servidor, use `docker exec`):

```bash
# lista as cópias do servidor
dotnet ConsultorioFinanceiro.Api.dll restaurar

# confere uma cópia e mostra os totais, sem mudar nada
dotnet ConsultorioFinanceiro.Api.dll restaurar financeiro-2027-01-31.db

# troca o banco por ela
dotnet ConsultorioFinanceiro.Api.dll restaurar financeiro-2027-01-31.db --confirmar
```

Depois, reinicie o serviço (**Manual Deploy > Restart service**). O comando guarda o banco anterior em `/data/backups`, com o
nome `antes-da-restauracao-...`, atualiza cópias de versões antigas e confere os totais depois da troca. Funciona também quando
o banco atual está estragado.

**A partir da cópia externa:** baixe o arquivo `.db.cifrado` no painel da Cloudflare, envie-o para `/data/backups` por
[SCP](https://render.com/docs/disks) e use o mesmo comando. Em outro servidor, configure antes a mesma `Backup__Chave`.

O que volta junto com a cópia, e precisa ser refeito:

- quem foi **anonimizado** depois dela volta com o nome: anonimize de novo;
- a senha e as passkeys voltam a ser as daquele dia.

O arquivo `antes-da-restauracao-...` não é apagado sozinho. Quando não precisar mais dele, apague-o: ele contém dados pessoais.

## Antes de colocar dados reais

- **Os dados ficam fora do Brasil.** O Render não tem servidores aqui (este usa a Virgínia, nos Estados Unidos), e o R2 guarda
  a cópia, já criptografada, na rede da Cloudflare. Isso é transferência internacional de dados sensíveis e segue a
  [Resolução CD/ANPD nº 19/2024](https://www.in.gov.br/en/web/dou/-/resolucao-cd/anpd-n-19-de-23-de-agosto-de-2024-580095396).
  Confira os contratos dos dois serviços e inclua a informação no termo entregue aos pacientes, com orientação jurídica
- Contrate um teste de invasão ou peça a revisão de alguém de fora
- Ligue a verificação em duas etapas nas contas do Render, da Cloudflare e do GitHub: quem entra nelas alcança o sistema
