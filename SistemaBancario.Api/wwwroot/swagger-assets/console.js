"use strict";

document.addEventListener("DOMContentLoaded", () => {
  const swagger = document.getElementById("swagger-ui");
  if (!swagger) return;

  document.documentElement.lang = "pt-BR";
  const consoleHeader = document.createElement("header");
  consoleHeader.className = "api-console";
  consoleHeader.innerHTML = `
    <nav class="api-nav" aria-label="Navegação">
      <a class="api-brand" href="../"><img class="api-brand-mark" src="../marca.svg" width="42" height="42" alt=""><span>Sistema Bancário <small>Documentação da API</small></span></a>
      <a class="api-back" href="../">Voltar ao sistema <span aria-hidden="true">↗</span></a>
    </nav>
    <section class="api-auth" aria-labelledby="api-auth-title">
      <div>
        <p class="api-kicker">Acesso protegido</p>
        <h1 id="api-auth-title">Autenticação da API</h1>
        <p>Entre com o CPF e a senha do sistema para gerar um token JWT e autorizar as requisições nesta página.</p>
      </div>
      <form id="api-login" aria-describedby="api-auth-note">
        <label for="api-cpf">CPF <input id="api-cpf" name="cpf" type="text" inputmode="numeric" autocomplete="username" maxlength="14" required></label>
        <label for="api-password">Senha <input id="api-password" name="senha" type="password" autocomplete="current-password" maxlength="128" required></label>
        <button type="submit">Autorizar</button>
        <p id="api-auth-note">Já tem um token? Use <strong>Authorize</strong> abaixo para inseri-lo ou encerrar a sessão.</p>
        <p id="api-login-status" role="status" aria-live="polite"></p>
      </form>
    </section>`;
  swagger.before(consoleHeader);

  const form = document.getElementById("api-login");
  const status = document.getElementById("api-login-status");
  const button = form.querySelector("button");
  const password = document.getElementById("api-password");

  function report(message, kind = "") {
    status.dataset.kind = kind;
    status.textContent = message;
  }

  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const ui = window.ui;
    if (!ui?.preauthorizeApiKey || !ui.specSelectors?.specJson()?.getIn(["components", "securitySchemes", "Bearer"])) {
      report("A documentação ainda está carregando. Tente novamente em instantes.", "error");
      return;
    }
    const cpf = document.getElementById("api-cpf").value.replace(/\D/g, "");
    if (cpf.length !== 11) {
      report("Informe um CPF com 11 dígitos.", "error");
      document.getElementById("api-cpf").focus();
      return;
    }

    button.disabled = true;
    report("Autorizando…");
    try {
      const response = await fetch(new URL("../api/auth/login", window.location.href), {
        method: "POST",
        headers: { "Content-Type": "application/json", Accept: "application/json" },
        cache: "no-store",
        body: JSON.stringify({ cpf, senha: password.value })
      });
      if (response.status === 401) {
        report("CPF ou senha incorretos.", "error");
        return;
      }
      if (!response.ok) {
        report("Não foi possível entrar. Confira os dados e tente novamente.", "error");
        return;
      }
      const { token } = await response.json();
      if (typeof token !== "string" || !token) {
        report("A API não retornou um token. Tente novamente.", "error");
        return;
      }
      ui.preauthorizeApiKey("Bearer", token);
      password.value = "";
      report("Token aplicado. Você já pode executar as operações da sua conta.", "success");
    } catch {
      report("Não foi possível conectar à API. Verifique se o sistema está em execução.", "error");
    } finally {
      button.disabled = false;
    }
  });
});
