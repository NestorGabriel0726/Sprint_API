# Sprint 3 | Sistema bancário

API REST em ASP.NET Core (.NET 10) com MySQL 8.4, autenticação JWT e interface responsiva em Bootstrap. O projeto de console original continua na solução.

## Rodar no Windows

Pré-requisitos: **SDK .NET 10** e **MySQL Server 8.4**, com o serviço MySQL em execução. Use PowerShell, VS Code ou uma versão do Visual Studio que ofereça suporte ao .NET 10. Não precisa clonar outro repositório nem instalar Node.js. O primeiro restore baixa as dependências do NuGet.

1. No GitHub, selecione **Code → Download ZIP** e extraia os arquivos.
2. Abra o PowerShell na pasta extraída que contém `SistemaBancario.slnx`.
3. Ajuste o usuário e a senha do seu MySQL na primeira linha abaixo. A demonstração usa um banco novo chamado `sprint_api`. O usuário do MySQL precisa ter permissão para criá-lo.

```powershell
$env:ConnectionStrings__Banco = 'Server=127.0.0.1;Port=3306;Database=sprint_api;User ID=root;Password=SUA_SENHA;'
$chave = New-Object byte[] 32
$gerador = [System.Security.Cryptography.RandomNumberGenerator]::Create()
$gerador.GetBytes($chave)
$gerador.Dispose()
$env:Jwt__Secret = [Convert]::ToBase64String($chave)

dotnet restore SistemaBancario.slnx
dotnet tool restore
dotnet ef database update --project SistemaBancario.Api
dotnet run --project SistemaBancario.Api --no-launch-profile --urls http://127.0.0.1:5080
```

4. Com a API em execução, abra [a interface](http://127.0.0.1:5080/) e [o Swagger](http://127.0.0.1:5080/swagger). Cadastre um cliente fictício: por exemplo, CPF `00000000001` e uma senha de teste com pelo menos oito caracteres. Use o token obtido em `/api/auth/login` em **Authorize** para testar as rotas protegidas no Swagger.

No Bash, o equivalente à configuração inicial é `export ConnectionStrings__Banco='...'` e `export Jwt__Secret="$(openssl rand -hex 32)"`; os comandos `dotnet` são iguais.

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

## Testes

Configure `SCT_TEST_DB` com uma conexão para **um banco descartável, já migrado** e `Jwt__Secret` com uma chave de teste. Rode `dotnet test SistemaBancario.slnx`. Para executar só os testes unitários sem MySQL:

```bash
dotnet test SistemaBancario.Api.Tests --filter 'FullyQualifiedName!~ApiIntegrationTests'
```

O GitHub Actions valida separadamente o esquema criado por migrations do EF Core e o banco criado pelo SQL original com a migração incremental.

> As seis versões diretas da API são as do material da aula. O Pomelo 9.0.0 traz o MySqlConnector 2.4.0 como dependência transitiva. Para a atividade, mantenha o MySQL local e use dados fictícios. Antes de expor o projeto em rede, revise o [aviso de segurança do conector](https://github.com/mysql-net/MySqlConnector/security/advisories/GHSA-473q-m89c-ghf8) e atualize a dependência ou configure TLS com CA explícita.
