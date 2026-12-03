# Sistema Bancário

API REST em ASP.NET Core (.NET 10) com MySQL 8.4, autenticação JWT e interface responsiva em Bootstrap. O projeto de console original continua na solução.

## Rodar no Windows: extraia e abra

1. Baixe em **Code → Download ZIP** e extraia a pasta.
2. Dê dois cliques em **`Iniciar-Sprint.cmd`**. Se estiver no Visual Studio com suporte ao .NET 10, abra `SistemaBancario.slnx`, selecione o perfil **Sprint API (demonstração)** e pressione **F5**.
3. Aguarde abrir [o sistema](http://127.0.0.1:5080/) no navegador. A documentação interativa está no [Swagger](http://127.0.0.1:5080/swagger).

**Pré-requisitos:** Windows x64, SDK .NET 10 x64 e internet na primeira execução. O MySQL 8.4 portátil é baixado do fornecedor e verificado por SHA-256 (aprox. 268 MiB). O download e a preparação podem levar alguns minutos. Se aparecer erro de biblioteca C++ ausente, use o [Microsoft Visual C++ Redistributable x64](https://learn.microsoft.com/pt-br/cpp/windows/latest-supported-vc-redist). Não precisa instalar um serviço MySQL, abrir o Workbench, criar a base, rodar migrations em outro terminal nem digitar senha ou chave JWT.

A API cria e atualiza um banco de demonstração em `%LOCALAPPDATA%\Sprint_API\Demo`, separado de qualquer MySQL já instalado. Banco e API escutam apenas no computador. Os dados locais permanecem entre execuções; a chave JWT muda a cada abertura, então basta entrar de novo. Use apenas dados fictícios. Para cadastrar de primeira, use por exemplo CPF `00000000001` e uma senha de teste com pelo menos oito caracteres.

Se preferir o terminal, basta `dotnet run --project SistemaBancario.Api` a partir da pasta extraída. O arquivo `global.json` mantém o build no SDK 10 mesmo em computadores com o SDK 11 instalado. O endereço padrão é `http://127.0.0.1:5080`.

### Alternativa: usar seu próprio MySQL

Ao definir uma conexão externa, a API não baixa nem inicia o MySQL portátil e não modifica seu banco automaticamente. Para uma base nova, com o serviço MySQL ligado, configure a conexão e a chave JWT no PowerShell:

```powershell
$env:ConnectionStrings__Banco = 'Server=127.0.0.1;Port=3306;Database=sprint_api;User ID=root;Password=SUA_SENHA;'
$chave = New-Object byte[] 32
$gerador = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$gerador.GetBytes($chave)
$gerador.Dispose()
$env:Jwt__Secret = [Convert]::ToBase64String($chave)
dotnet tool restore
dotnet ef database update --project SistemaBancario.Api
dotnet run --project SistemaBancario.Api
```

Em outros sistemas operacionais, utilize esse modo com MySQL instalado. No Bash, configure a conexão com `export ConnectionStrings__Banco='...'` e a chave com `export Jwt__Secret="$(openssl rand -hex 32)"`; os comandos `dotnet` não mudam.

### Alternativa: instalar com o SQL original

A pasta [Database](Database/) já contém os três scripts. Em uma instância de teste, execute na ordem:

1. [Sprint_SQL_Nestor_Gabriel_Oliveira_Ramos.sql](Database/Sprint_SQL_Nestor_Gabriel_Oliveira_Ramos.sql)
2. [Sprint_SQL_API_Migration.sql](Database/Sprint_SQL_API_Migration.sql)
3. [Sprint_SQL_API_Tipo_Conta.sql](Database/Sprint_SQL_API_Tipo_Conta.sql)

Nesse caminho, use `Database=sistema_bancario` na conexão e **não execute** `dotnet ef database update` sobre as tabelas criadas pelo SQL. O SQL original não cria usuários com senha para a API. Cadastre um cliente fictício pela interface.

Não versionamos a senha do MySQL nem a chave JWT. Para repetir o teste em um novo terminal, defina novamente as variáveis de ambiente.

## Demonstração

1. Cadastre um cliente fictício e entre com CPF e senha.
2. Crie uma conta corrente e deposite R$ 100,00.
3. Saque R$ 10,00. O débito é de R$ 12,50 (inclui taxa de R$ 2,50); o saldo fica em R$ 87,50. Confira as duas movimentações no histórico.
4. Crie outra conta sem movimentações para demonstrar edição e exclusão. Contas com movimentações ou vínculos não podem ser alteradas ou excluídas.
5. Sem um token, o endpoint de contas retorna 401. A API filtra as operações pelo titular autenticado.

A interface utiliza `fetch` e os quatro verbos do desafio: GET, POST, PUT e DELETE. Os controllers recebem e validam DTOs, os serviços coordenam as operações, os modelos preservam as regras de cada tipo de conta e o repositório persiste dados com EF Core via Pomelo. A atualização do saldo e o registro da transação ocorrem juntos, sob bloqueio da conta.

## Testar a autenticação no Swagger

1. Cadastre um perfil fictício pela [interface](http://127.0.0.1:5080/). O cadastro inicial é público; ele cria o próprio perfil, não uma conta bancária.
2. Abra o [Swagger](http://127.0.0.1:5080/swagger). Antes de autorizar, execute `POST /api/contas` com `{"tipo":"CORRENTE"}`: a API responde **401** e não cria a conta.
3. No painel **Autenticação da API**, informe o CPF e a senha cadastrados e clique em **Autorizar**. O servidor valida o login, gera o JWT e o Swagger o usa nas operações protegidas, sem copiar e colar.
4. Repita `POST /api/contas`: a API responde **201** com o número da conta. Use-o para testar um depósito ou, numa conta sem movimentações, edição e exclusão.
5. No botão nativo **Authorize**, clique em **Logout** para retirar o JWT do Swagger e confirmar que a mesma operação volta a retornar **401**.

Para ver o JWT manualmente, execute `POST /api/auth/login`, copie apenas o valor de `token` e cole-o em **Authorize**, sem o prefixo `Bearer`. Tokens ausentes, inválidos ou vencidos são recusados. O token do Swagger não persiste ao recarregar a página.

## Testes

Configure `SCT_TEST_DB` com uma conexão para **um banco descartável, já migrado** e `Jwt__Secret` com uma chave de teste. Rode `dotnet test SistemaBancario.slnx`. Para executar só os testes unitários sem MySQL:

```bash
dotnet test SistemaBancario.Api.Tests --filter 'FullyQualifiedName!~ApiIntegrationTests'
```

O GitHub Actions verifica o esquema criado por migrations do EF Core, o SQL original com as migrações incrementais e o fluxo automático da API em Windows x64, sem serviço MySQL configurado.

> As seis versões diretas da API são as do material da aula. O Pomelo 9.0.0 traz o MySqlConnector 2.4.0 como dependência transitiva. Para a atividade, mantenha o MySQL local e use dados fictícios. Antes de expor o projeto em rede, revise o [aviso de segurança do conector](https://github.com/mysql-net/MySqlConnector/security/advisories/GHSA-473q-m89c-ghf8) e atualize a dependência ou configure TLS com CA explícita.
