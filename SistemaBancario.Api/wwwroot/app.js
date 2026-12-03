const $ = (selector) => document.querySelector(selector);
const dinheiro = new Intl.NumberFormat("pt-BR", { style: "currency", currency: "BRL" });
const dataHora = new Intl.DateTimeFormat("pt-BR", { dateStyle: "short", timeStyle: "short" });
const transacoes = { CREDITO: "Depósito", DEBITO: "Saque", RENDIMENTO: "Rendimento", EMPRESTIMO: "Empréstimo" };
const tipos = { CORRENTE: "Corrente", POUPANCA: "Poupança", EMPRESARIAL: "Empresarial" };
let token = sessionStorage.getItem("token");
localStorage.removeItem("token"); // Remove tokens stored by the earlier version.
let operacao = null;
let contasIdentificadas = [];
let numeroExibido = "";

function mensagem(texto, erro = false) {
  const status = $("#msg");
  status.className = "mensagem" + (texto ? " alert " + (erro ? "alert-danger" : "alert-info") : "");
  status.textContent = texto;
}

function mostrarAcesso() {
  sessionStorage.removeItem("token");
  token = null;
  $("#painel").hidden = true;
  $("#acesso").hidden = false;
  $("#sair").hidden = true;
  $("#area-cliente").hidden = false;
  mostrarCadastro(false, false);
  $("#login").reset();
  $("#contas").replaceChildren(estadoContas("Carregando contas…"));
  atualizarResumo(null);
  atualizarIdentificacao(null);
  for (const dialog of document.querySelectorAll("dialog[open]")) dialog.close();
  $("#login-cpf").focus();
}

async function api(caminho, opcoes = {}) {
  const tokenDaRequisicao = token;
  const resposta = await fetch(caminho, {
    ...opcoes,
    headers: {
      ...(opcoes.body ? { "Content-Type": "application/json" } : {}),
      ...(tokenDaRequisicao ? { Authorization: "Bearer " + tokenDaRequisicao } : {})
    }
  });

  const dados = resposta.status === 204 ? null : await resposta.json().catch(() => null);

  if (resposta.status === 401 && tokenDaRequisicao && token === tokenDaRequisicao) {
    mostrarAcesso();
    throw new Error("Sessão expirada. Entre novamente.");
  }

  if (!resposta.ok) {
    const validacao = Object.values(dados?.errors || {}).flat()[0];
    throw new Error(dados?.mensagem || validacao || dados?.detail || dados?.title ||
      "Não foi possível concluir a operação (HTTP " + resposta.status + ").");
  }

  return dados;
}

function mostrarPainel() {
  $("#painel").hidden = false;
  $("#acesso").hidden = true;
  $("#sair").hidden = false;
  $("#area-cliente").hidden = true;
}

async function entrar(dados) {
  token = dados.token;
  sessionStorage.setItem("token", token);
  mostrarPainel();
  $("#titulo-painel").focus();
  await listarContas();
}

function tratarFormulario(seletor, executar) {
  const form = $(seletor);
  form.addEventListener("submit", async (event) => {
    event.preventDefault();
    const botao = form.querySelector("[type=submit]");
    if (botao.disabled) return;
    botao.disabled = true;
    botao.setAttribute("aria-busy", "true");
    const erroLocal = form.querySelector("[role=alert]");
    if (erroLocal) erroLocal.hidden = true;
    const rotulo = botao.textContent;
    botao.textContent = "Aguarde…";
    mensagem("");
    try {
      await executar(new FormData(form));
    } catch (erro) {
      if (erroLocal && !token) {
        erroLocal.textContent = erro.message;
        erroLocal.hidden = false;
        erroLocal.focus();
      } else mensagem(erro.message, true);
    } finally {
      botao.textContent = rotulo;
      botao.removeAttribute("aria-busy");
      botao.disabled = false;
    }
  });
}

tratarFormulario("#login", async (form) => {
  await entrar(await api("/api/auth/login", {
    method: "POST",
    body: JSON.stringify(Object.fromEntries(form))
  }));
  $("#login").reset();
  mensagem("Login realizado com sucesso.");
});

tratarFormulario("#register", async (form) => {
  const dados = Object.fromEntries(form);
  dados.endereco = dados.endereco || null;
  dados.dataNascimento = dados.dataNascimento || null;
  await entrar(await api("/api/auth/registrar", {
    method: "POST",
    body: JSON.stringify(dados)
  }));
  $("#register").reset();
  mensagem("Cadastro realizado com sucesso.");
});

function mostrarCadastro(aberto, focar) {
  $("#cadastro").hidden = !aberto;
  $("#entrar").hidden = aberto;
  for (const erro of $("#acesso").querySelectorAll("[role=alert]")) erro.hidden = true;
  if (focar) {
    mensagem("");
    $(aberto ? "#cadastro-nome" : "#login-cpf").focus();
  }
}

$("#toggle").addEventListener("click", () => mostrarCadastro(true, true));
$("#voltar-login").addEventListener("click", () => mostrarCadastro(false, true));

tratarFormulario("#nova", async (form) => {
  await api("/api/contas", {
    method: "POST",
    body: JSON.stringify({ tipo: form.get("tipo") })
  });
  await listarContas();
  mensagem("Conta criada.");
});

function celula(texto, classe = "") {
  const td = document.createElement("td");
  td.textContent = texto;
  td.className = classe;
  return td;
}

function linhaVazia(texto, colunas) {
  const tr = document.createElement("tr");
  const td = celula(texto, "text-body-secondary py-3");
  td.colSpan = colunas;
  tr.appendChild(td);
  return tr;
}

function criarBotao(rotulo, acao, conta) {
  const botao = document.createElement("button");
  botao.type = "button";
  botao.className = "btn btn-sm " + (acao === "excluir" ? "btn-outline-danger" : acao === "depositar" ? "btn-primary" : "btn-outline-secondary");
  botao.textContent = rotulo;
  botao.setAttribute("aria-label", rotulo + " · conta " + conta.numeroConta);
  botao.dataset.acao = acao;
  botao.dataset.numero = conta.numeroConta;
  botao.dataset.tipo = conta.tipo;
  return botao;
}

function elemento(tag, texto, classe) {
  const item = document.createElement(tag);
  item.textContent = texto;
  if (classe) item.className = classe;
  return item;
}

function estadoContas(texto) {
  return elemento("li", texto, "conta-vazia");
}

function criarCartaoConta(conta) {
  const item = elemento("li", "", "conta");
  const cabecalho = elemento("header", "", "conta-cabecalho");
  const identificacao = document.createElement("div");
  identificacao.append(
    elemento("h3", tipos[conta.tipo] || conta.tipo),
    elemento("p", "Conta " + conta.numeroConta, "conta-identificador")
  );
  const valores = elemento("dl", "", "conta-valores");
  valores.append(elemento("dt", "Saldo"), elemento("dd", dinheiro.format(conta.saldo), "conta-saldo"));
  cabecalho.append(identificacao, valores);

  const acoes = elemento("div", "", "conta-acoes");
  acoes.append(
    criarBotao("Depositar", "depositar", conta),
    criarBotao("Sacar", "sacar", conta),
    criarBotao("Ver extrato", "historico", conta),
    criarBotao("Alterar tipo", "alterar", conta)
  );
  if (conta.tipo === "POUPANCA") {
    acoes.appendChild(criarBotao("Aplicar rendimento", "rendimento", conta));
  }
  if (conta.tipo === "EMPRESARIAL") {
    acoes.appendChild(criarBotao("Solicitar empréstimo", "emprestimo", conta));
  }
  acoes.appendChild(criarBotao("Excluir", "excluir", conta));
  item.append(cabecalho, acoes);
  return item;
}

function atualizarResumo(contas) {
  if (!contas) {
    $("#saldo-total").textContent = "—";
    $("#quantidade-contas").textContent = "Somatório das suas contas em reais";
    return;
  }
  const total = contas.reduce((soma, conta) => soma + Math.round(Number(conta.saldo) * 100), 0);
  $("#saldo-total").textContent = dinheiro.format(total / 100);
  $("#quantidade-contas").textContent = contas.length === 1 ? "1 conta bancária" : contas.length + " contas bancárias";
}

// Usado apenas como rótulo após a API validar a sessão. Não decide permissões.
function nomeDaSessao() {
  try {
    const base64 = token.split(".")[1].replace(/-/g, "+").replace(/_/g, "/");
    const bytes = Uint8Array.from(atob(base64), (caractere) => caractere.charCodeAt(0));
    const dados = JSON.parse(new TextDecoder().decode(bytes));
    const nome = dados["http://schemas.xmlsoap.org/ws/2005/05/identity/claims/name"];
    return typeof nome === "string" ? nome : "";
  } catch {
    return "";
  }
}

function mostrarIdentificacao(conta, semConta = false) {
  $("#identificacao-tipo").textContent = conta ? (tipos[conta.tipo] || conta.tipo) : "—";
  $("#identificacao-numero").textContent = conta?.numeroConta || "—";
  $("#identificacao-titular").textContent = conta?.titular || (semConta ? nomeDaSessao() : "") || "—";
}

function atualizarIdentificacao(contas) {
  contasIdentificadas = contas ?? [];
  const conta = contasIdentificadas.find((item) => item.numeroConta === numeroExibido) || contasIdentificadas[0];
  numeroExibido = conta?.numeroConta || "";

  const seletor = $("#conta-exibida");
  seletor.replaceChildren();
  $("#escolha-conta").hidden = contasIdentificadas.length < 2;
  if (contasIdentificadas.length > 1) {
    const opcoes = contasIdentificadas.map((item) =>
      new Option((tipos[item.tipo] || item.tipo) + " · " + item.numeroConta, item.numeroConta));
    seletor.replaceChildren(...opcoes);
    seletor.value = numeroExibido;
  }
  mostrarIdentificacao(conta, contas?.length === 0);
}

$("#conta-exibida").addEventListener("change", (event) => {
  const conta = contasIdentificadas.find((item) => item.numeroConta === event.target.value);
  if (!conta) return;
  numeroExibido = conta.numeroConta;
  mostrarIdentificacao(conta);
});

async function listarContas() {
  const sessao = token;
  try {
    const contas = await api("/api/contas");
    if (token !== sessao) return;
    const lista = contas.length ? contas.map(criarCartaoConta) : [estadoContas("Você ainda não tem contas. Selecione um tipo e use o botão Criar conta para começar.")];
    $("#contas").replaceChildren(...lista);
    atualizarResumo(contas);
    atualizarIdentificacao(contas);
  } catch (erro) {
    if (token && token === sessao) {
      $("#contas").replaceChildren(estadoContas("Não foi possível carregar as contas. Atualize a página para tentar novamente."));
      atualizarResumo(null);
      atualizarIdentificacao(null);
    }
    throw erro;
  }
}

async function mostrarHistorico(rota) {
  const sessao = token;
  const historico = await api(rota + "/transacoes");
  if (token !== sessao) return;
  const linhas = historico.map((item) => {
    const linha = document.createElement("tr");
    const data = new Date(item.data);
    linha.append(
      celula(Number.isNaN(data.getTime()) ? "Data indisponível" : dataHora.format(data)),
      celula(transacoes[item.tipo] || item.tipo),
      celula(dinheiro.format(item.valor), "conta-saldo")
    );
    return linha;
  });
  $("#historico-linhas").replaceChildren(...(linhas.length ? linhas : [linhaVazia("Sem transações.", 3)]));
  $("#historico").showModal();
}

const operacoes = {
  depositar: { titulo: "Depositar", rota: "/depositos", usaValor: true },
  sacar: { titulo: "Sacar", rota: "/saques", usaValor: true },
  emprestimo: { titulo: "Solicitar empréstimo", rota: "/emprestimos", usaValor: true },
  rendimento: { titulo: "Aplicar rendimento", rota: "/rendimento" },
  alterar: { titulo: "Alterar tipo de conta", metodo: "PUT" },
  excluir: { titulo: "Excluir conta", metodo: "DELETE" }
};

function abrirOperacao(acao, rota, tipo) {
  const config = operacoes[acao];
  if (!config) return;
  operacao = { acao, rota, config };
  $("#operacao-form").reset();
  $("#operacao-titulo").textContent = config.titulo;
  $("#operacao-erro").hidden = true;
  $("#operacao-valor-grupo").hidden = !config.usaValor;
  $("#operacao-valor").disabled = !config.usaValor;
  $("#operacao-valor").required = Boolean(config.usaValor);
  $("#operacao-tipo-grupo").hidden = acao !== "alterar";
  $("#operacao-tipo").disabled = acao !== "alterar";
  $("#operacao-tipo").value = tipo;
  $("#operacao-aviso").hidden = acao !== "excluir";
  const confirmar = $("#operacao-confirmar");
  confirmar.className = "btn " + (acao === "excluir" ? "btn-danger" : "btn-primary");
  confirmar.textContent = acao === "excluir" ? "Excluir conta" : "Confirmar";
  $("#operacao").showModal();
  if (config.usaValor) $("#operacao-valor").focus();
  else if (acao === "alterar") $("#operacao-tipo").focus();
}

$("#contas").addEventListener("click", async (event) => {
  const botao = event.target.closest("button[data-acao]");
  if (!botao || botao.disabled) return;
  const { numero, acao, tipo } = botao.dataset;
  const rota = "/api/contas/" + encodeURIComponent(numero);
  if (acao !== "historico") {
    abrirOperacao(acao, rota, tipo);
    return;
  }
  botao.disabled = true;
  try {
    await mostrarHistorico(rota);
  } catch (erro) {
    mensagem(erro.message, true);
  } finally {
    botao.disabled = false;
  }
});

$("#operacao-cancelar").addEventListener("click", () => $("#operacao").close());
$("#operacao").addEventListener("cancel", (event) => {
  if ($("#operacao-confirmar").disabled) event.preventDefault();
});
$("#operacao-form").addEventListener("submit", async (event) => {
  event.preventDefault();
  const confirmar = $("#operacao-confirmar");
  if (!operacao || confirmar.disabled) return;
  const { acao, rota, config } = operacao;
  let dados;
  if (config.usaValor) dados = { valor: $("#operacao-valor").valueAsNumber };
  if (acao === "alterar") dados = { tipo: $("#operacao-tipo").value };
  confirmar.disabled = true;
  $("#operacao-cancelar").disabled = true;
  const erroVisivel = $("#operacao-erro");
  erroVisivel.hidden = true;
  try {
    const sessao = token;
    const resultado = await api(rota + (config.rota || ""), {
      method: config.metodo || "POST",
      ...(dados ? { body: JSON.stringify(dados) } : {})
    });
    if (sessao !== token) return;
    $("#operacao").close();
    await listarContas();
    const botoes = $("#contas").querySelectorAll("button[data-acao]");
    const destino = Array.from(botoes).find((botao) =>
      botao.dataset.acao === acao && rota.endsWith("/" + encodeURIComponent(botao.dataset.numero)));
    (destino || $("#nova-tipo")).focus();

    const mensagens = {
      excluir: "Conta excluída.",
      alterar: "Tipo da conta atualizado.",
      rendimento: () => "Rendimento aplicado: " + dinheiro.format(resultado.rendimento),
      emprestimo: () => "Empréstimo aprovado. Limite restante: " + dinheiro.format(resultado.limiteDisponivel)
    };
    const retorno = mensagens[acao] || (() => "Operação concluída. Saldo da conta: " + dinheiro.format(resultado.saldo));
    mensagem(typeof retorno === "function" ? retorno() : retorno);
  } catch (erro) {
    if ($("#operacao").open) {
      erroVisivel.textContent = erro.message;
      erroVisivel.hidden = false;
    } else {
      mensagem(erro.message, true);
    }
  } finally {
    confirmar.disabled = false;
    $("#operacao-cancelar").disabled = false;
  }
});

$("#sair").addEventListener("click", () => {
  mostrarAcesso();
  mensagem("Você saiu da sua conta.");
});

if (token) {
  mostrarPainel();
  listarContas().catch((erro) => mensagem(erro.message, true));
}
