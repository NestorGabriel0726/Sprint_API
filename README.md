# BANCO NEST

Projeto do curso de Back-end. É um sistema bancário de demonstração em C# com ASP.NET Core e MySQL. Dá para criar contas, fazer depósitos e saques e consultar o extrato.

## Como rodar no Windows

É preciso ter o SDK do .NET 10 (x64) e internet na primeira execução.

1. No GitHub, clique em **Code → Download ZIP** e extraia a pasta.
2. Abra o arquivo `Iniciar-Sprint.cmd`. Na primeira vez, ele baixa e prepara o MySQL, o que pode levar alguns minutos.
3. O sistema abre no navegador. Se não abrir sozinho, acesse [localhost:5080](http://127.0.0.1:5080/).

O sistema roda só no seu computador. Use dados fictícios. Se o Windows indicar que falta uma biblioteca C++, instale o [Visual C++ Redistributable x64](https://learn.microsoft.com/pt-br/cpp/windows/latest-supported-vc-redist) e tente de novo.

## Como testar o token no Swagger

1. Faça um cadastro de teste no sistema. Por exemplo: CPF `00000000001` e uma senha de pelo menos 8 caracteres.
2. Abra a [Documentação da API](http://127.0.0.1:5080/swagger). Em `POST /api/contas`, clique em **Try it out** e envie `{"tipo":"CORRENTE"}`. Sem token, o retorno é `401`.
3. No painel **Autenticação da API**, preencha o CPF e a senha do cadastro e clique em **Autorizar**. O Swagger passa a usar o token JWT do login.
4. Repita a requisição. O retorno agora é `201`, com os dados da conta criada. Para retirar o token, use **Authorize → Logout**.

Para ver o token manualmente, execute `POST /api/auth/login` e cole o valor de `token` em **Authorize**, sem escrever `Bearer`.
