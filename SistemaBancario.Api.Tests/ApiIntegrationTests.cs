using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Security.Claims;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Configuration;
using Microsoft.IdentityModel.Tokens;
using Xunit;

namespace SistemaBancario.Api.Tests;

public sealed class BancoApiFactory : WebApplicationFactory<Program>
{
    internal const string ChaveJwt = "chave-exclusiva-de-integracao-com-mais-de-32-bytes";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        var connectionString = Environment.GetEnvironmentVariable("SCT_TEST_DB");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("Defina SCT_TEST_DB apontando para o MySQL de testes.");

        builder.UseEnvironment("Testing");
        builder.ConfigureAppConfiguration((_, configuration) =>
        {
            configuration.AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Jwt:Secret"] = ChaveJwt,
                ["Jwt:Issuer"] = "SistemaBancario.Api",
                ["Jwt:Audience"] = "SistemaBancario.Frontend",
                ["Jwt:ExpirationHours"] = "2",
                ["ConnectionStrings:Banco"] = connectionString
            });
        });
    }
}

public sealed class ApiIntegrationTests(BancoApiFactory factory) : IClassFixture<BancoApiFactory>
{
    private readonly BancoApiFactory _factory = factory;
    private readonly HttpClient _client = factory.CreateClient();

    [Fact]
    public async Task FluxoHttpEIntegracaoMySql_DeveExecutarOperacoesComAutorizacaoEIsolamento()
    {
        var health = await _client.GetAsync("/api/health");
        Assert.Equal(HttpStatusCode.OK, health.StatusCode);

        var semToken = await _client.GetAsync("/api/contas");
        Assert.Equal(HttpStatusCode.Unauthorized, semToken.StatusCode);

        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "token-invalido");
        var tokenInvalido = await _client.GetAsync("/api/contas");
        Assert.Equal(HttpStatusCode.Unauthorized, tokenInvalido.StatusCode);
        _client.DefaultRequestHeaders.Authorization = null;

        var cpf = GerarCpfTeste();
        var registro = await _client.PostAsJsonAsync("/api/auth/registrar", new
        {
            nome = "Usuário de Integração",
            cpf,
            senha = "SenhaForte@123",
            endereco = "Rua de Testes",
            dataNascimento = "1990-01-01"
        });
        Assert.Equal(HttpStatusCode.OK, registro.StatusCode);
        var tokenRegistro = await LerString(registro, "token");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenRegistro);

        var duplicado = await _client.PostAsJsonAsync("/api/auth/registrar", new
        {
            nome = "Usuário de Integração",
            cpf,
            senha = "OutraSenha@123"
        });
        Assert.Equal(HttpStatusCode.Conflict, duplicado.StatusCode);

        var login = await _client.PostAsJsonAsync("/api/auth/login", new { cpf, senha = "SenhaForte@123" });
        Assert.Equal(HttpStatusCode.OK, login.StatusCode);
        var tokenLogin = await LerString(login, "token");
        _client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenLogin);

        var contaCorrente = await CriarConta("CORRENTE");
        var contaCorrenteNumero = await LerString(contaCorrente, "numeroConta");

        var deposito = await _client.PostAsJsonAsync(
            $"/api/contas/{contaCorrenteNumero}/depositos", new { valor = 100m });
        Assert.Equal(HttpStatusCode.OK, deposito.StatusCode);
        Assert.Equal(100m, await LerDecimal(deposito, "saldo"));

        var saque = await _client.PostAsJsonAsync(
            $"/api/contas/{contaCorrenteNumero}/saques", new { valor = 10m });
        Assert.Equal(HttpStatusCode.OK, saque.StatusCode);
        var saqueJson = await saque.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(87.50m, saqueJson.GetProperty("saldo").GetDecimal());
        Assert.Equal(2.50m, saqueJson.GetProperty("taxaSaque").GetDecimal());
        Assert.Equal(12.50m, saqueJson.GetProperty("valorDebitado").GetDecimal());

        var saqueSemSaldo = await _client.PostAsJsonAsync(
            $"/api/contas/{contaCorrenteNumero}/saques", new { valor = 100m });
        Assert.Equal(HttpStatusCode.BadRequest, saqueSemSaldo.StatusCode);

        var depositoFracionado = await _client.PostAsJsonAsync(
            $"/api/contas/{contaCorrenteNumero}/depositos", new { valor = 0.001m });
        Assert.Equal(HttpStatusCode.BadRequest, depositoFracionado.StatusCode);

        var historico = await _client.GetFromJsonAsync<JsonElement>(
            $"/api/contas/{contaCorrenteNumero}/transacoes");
        Assert.Equal(2, historico.GetArrayLength());

        var atualizarContaMovimentada = await _client.PutAsJsonAsync(
            $"/api/contas/{contaCorrenteNumero}", new { tipo = "POUPANCA" });
        Assert.Equal(HttpStatusCode.Conflict, atualizarContaMovimentada.StatusCode);

        var excluirContaComSaldo = await _client.DeleteAsync($"/api/contas/{contaCorrenteNumero}");
        Assert.Equal(HttpStatusCode.Conflict, excluirContaComSaldo.StatusCode);

        var contaPoupanca = await CriarConta("POUPANCA");
        var poupancaNumero = await LerString(contaPoupanca, "numeroConta");
        var depositoPoupanca = await _client.PostAsJsonAsync(
            $"/api/contas/{poupancaNumero}/depositos", new { valor = 200m });
        Assert.Equal(HttpStatusCode.OK, depositoPoupanca.StatusCode);

        var rendimento = await _client.PostAsync($"/api/contas/{poupancaNumero}/rendimento", null);
        Assert.Equal(HttpStatusCode.OK, rendimento.StatusCode);
        var rendimentoJson = await rendimento.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(201m, rendimentoJson.GetProperty("saldo").GetDecimal());
        Assert.Equal(1m, rendimentoJson.GetProperty("rendimento").GetDecimal());

        var emprestimoEmPoupanca = await _client.PostAsJsonAsync(
            $"/api/contas/{poupancaNumero}/emprestimos", new { valor = 100m });
        Assert.Equal(HttpStatusCode.BadRequest, emprestimoEmPoupanca.StatusCode);

        var contaEmpresarial = await CriarConta("EMPRESARIAL");
        var empresarialNumero = await LerString(contaEmpresarial, "numeroConta");
        var emprestimo = await _client.PostAsJsonAsync(
            $"/api/contas/{empresarialNumero}/emprestimos", new { valor = 3000m });
        Assert.Equal(HttpStatusCode.OK, emprestimo.StatusCode);
        var emprestimoJson = await emprestimo.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(3000m, emprestimoJson.GetProperty("saldo").GetDecimal());
        Assert.Equal(2000m, emprestimoJson.GetProperty("limiteDisponivel").GetDecimal());

        var acimaDoLimite = await _client.PostAsJsonAsync(
            $"/api/contas/{empresarialNumero}/emprestimos", new { valor = 2001m });
        Assert.Equal(HttpStatusCode.BadRequest, acimaDoLimite.StatusCode);

        var contaVazia = await CriarConta("CORRENTE");
        var contaVaziaNumero = await LerString(contaVazia, "numeroConta");
        var alteracao = await _client.PutAsJsonAsync(
            $"/api/contas/{contaVaziaNumero}", new { tipo = "POUPANCA" });
        Assert.Equal(HttpStatusCode.NoContent, alteracao.StatusCode);

        var contaAlterada = await _client.GetFromJsonAsync<JsonElement>($"/api/contas/{contaVaziaNumero}");
        Assert.Equal("POUPANCA", contaAlterada.GetProperty("tipo").GetString());

        var exclusao = await _client.DeleteAsync($"/api/contas/{contaVaziaNumero}");
        Assert.Equal(HttpStatusCode.NoContent, exclusao.StatusCode);

        var segundoCliente = _factory.CreateClient();
        var cpfSegundo = GerarCpfTeste();
        var registroSegundo = await segundoCliente.PostAsJsonAsync("/api/auth/registrar", new
        {
            nome = "Segundo Cliente",
            cpf = cpfSegundo,
            senha = "SenhaForte@456"
        });
        Assert.Equal(HttpStatusCode.OK, registroSegundo.StatusCode);
        var tokenSegundo = await LerString(registroSegundo, "token");
        segundoCliente.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokenSegundo);

        var contaSegundoCliente = await segundoCliente.PostAsJsonAsync("/api/contas", new { tipo = "CORRENTE" });
        Assert.Equal(HttpStatusCode.Created, contaSegundoCliente.StatusCode);
        var numeroSegundoCliente = await LerString(contaSegundoCliente, "numeroConta");

        var tentativaAcessoOutroTitular = await _client.GetAsync($"/api/contas/{numeroSegundoCliente}");
        Assert.Equal(HttpStatusCode.NotFound, tentativaAcessoOutroTitular.StatusCode);

        var editarContaDeOutro = await _client.PutAsJsonAsync($"/api/contas/{numeroSegundoCliente}", new { tipo = "POUPANCA" });
        Assert.Equal(HttpStatusCode.NotFound, editarContaDeOutro.StatusCode);
        var excluirContaDeOutro = await _client.DeleteAsync($"/api/contas/{numeroSegundoCliente}");
        Assert.Equal(HttpStatusCode.NotFound, excluirContaDeOutro.StatusCode);
        var minhasContas = await _client.GetFromJsonAsync<JsonElement>("/api/contas");
        Assert.DoesNotContain(minhasContas.EnumerateArray(), c => c.GetProperty("numeroConta").GetString() == numeroSegundoCliente);

        var historicoContaInexistente = await _client.GetAsync("/api/contas/conta-inexistente/transacoes");
        Assert.Equal(HttpStatusCode.NotFound, historicoContaInexistente.StatusCode);
    }

    [Fact]
    public async Task Swagger_DeclaraBearerSomenteNasOperacoesProtegidas()
    {
        using var resposta = await _client.GetAsync("/swagger/v1/swagger.json");
        resposta.EnsureSuccessStatusCode();
        using var documento = JsonDocument.Parse(await resposta.Content.ReadAsStringAsync());
        var raiz = documento.RootElement;
        var bearer = raiz.GetProperty("components").GetProperty("securitySchemes").GetProperty("Bearer");
        Assert.Equal("http", bearer.GetProperty("type").GetString());
        Assert.Equal("bearer", bearer.GetProperty("scheme").GetString());

        var rotas = raiz.GetProperty("paths");
        foreach (var rota in rotas.EnumerateObject().Where(r => r.Name.StartsWith("/api/contas")))
        {
            foreach (var operacao in rota.Value.EnumerateObject())
            {
                var seguranca = operacao.Value.GetProperty("security");
                Assert.Contains(seguranca.EnumerateArray(), requisito => requisito.TryGetProperty("Bearer", out _));
            }
        }
        Assert.False(rotas.GetProperty("/api/auth/login").GetProperty("post").TryGetProperty("security", out _));
        var pagina = await _client.GetStringAsync("/swagger/index.html");
        Assert.Contains("width=device-width, initial-scale=1", pagina);
        Assert.Contains("../swagger-assets/console.js", pagina);
        Assert.Contains("../swagger-assets/console.css", pagina);
        Assert.Equal(HttpStatusCode.OK, (await _client.GetAsync("/swagger-assets/console.js")).StatusCode);
    }

    [Theory]
    [InlineData("POST", "/api/contas")]
    [InlineData("PUT", "/api/contas/123")]
    [InlineData("DELETE", "/api/contas/123")]
    [InlineData("POST", "/api/contas/123/depositos")]
    [InlineData("POST", "/api/contas/123/saques")]
    [InlineData("POST", "/api/contas/123/rendimento")]
    [InlineData("POST", "/api/contas/123/emprestimos")]
    public async Task AlteracoesBancarias_RecusamTokenAusenteOuInvalido(string verbo, string caminho)
    {
        foreach (var token in new string?[] { null, "token-invalido" })
        {
            using var requisicao = new HttpRequestMessage(new HttpMethod(verbo), caminho);
            if (token is not null)
                requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
            if (verbo != "DELETE")
                requisicao.Content = JsonContent.Create(new { tipo = "CORRENTE", valor = 100m });

            using var resposta = await _client.SendAsync(requisicao);
            Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
        }
    }

    [Fact]
    public async Task CriarConta_RecusaTokenVencidoMesmoComAssinaturaCorreta()
    {
        var chave = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(BancoApiFactory.ChaveJwt));
        var vencido = new JwtSecurityToken(
            issuer: "SistemaBancario.Api",
            audience: "SistemaBancario.Frontend",
            claims: [new Claim(ClaimTypes.NameIdentifier, "cliente-de-teste")],
            notBefore: DateTime.UtcNow.AddHours(-2),
            expires: DateTime.UtcNow.AddHours(-1),
            signingCredentials: new SigningCredentials(chave, SecurityAlgorithms.HmacSha256));

        using var requisicao = new HttpRequestMessage(HttpMethod.Post, "/api/contas");
        requisicao.Headers.Authorization = new AuthenticationHeaderValue("Bearer", new JwtSecurityTokenHandler().WriteToken(vencido));
        requisicao.Content = JsonContent.Create(new { tipo = "CORRENTE" });
        using var resposta = await _client.SendAsync(requisicao);
        Assert.Equal(HttpStatusCode.Unauthorized, resposta.StatusCode);
    }

    private async Task<HttpResponseMessage> CriarConta(string tipo) =>
        await _client.PostAsJsonAsync("/api/contas", new { tipo });

    private static async Task<string> LerString(HttpResponseMessage response, string propriedade)
    {
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return json.RootElement.GetProperty(propriedade).GetString()!;
    }

    private static async Task<decimal> LerDecimal(HttpResponseMessage response, string propriedade)
    {
        using var json = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync());
        return json.RootElement.GetProperty(propriedade).GetDecimal();
    }

    private static string GerarCpfTeste() =>
        $"{Random.Shared.Next(100, 999)}{Random.Shared.Next(100, 999)}{Random.Shared.Next(100, 999)}{Random.Shared.Next(10, 99)}";
}
