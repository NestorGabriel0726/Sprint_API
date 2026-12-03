-- Migração incremental para autenticação e parâmetros financeiros da API REST.
-- Execute uma única vez, depois do script original Sprint_SQL_Nestor_Gabriel_Oliveira_Ramos.sql.
USE sistema_bancario;

CREATE TABLE IF NOT EXISTS api_usuarios (
    titular_id VARCHAR(50) NOT NULL,
    senha_hash VARCHAR(255) NOT NULL,
    criado_em DATETIME NOT NULL DEFAULT CURRENT_TIMESTAMP,
    PRIMARY KEY (titular_id),
    CONSTRAINT fk_api_usuarios_cliente
        FOREIGN KEY (titular_id) REFERENCES clientes(titular_id)
        ON DELETE CASCADE
) ENGINE=InnoDB;

-- Parâmetros persistentes necessários para manter as regras das subclasses bancárias.
-- O script deve ser aplicado uma única vez a cada banco existente.
ALTER TABLE conta
    ADD COLUMN taxa_saque DECIMAL(10,2) NOT NULL DEFAULT 2.50,
    ADD COLUMN rendimento_percentual DECIMAL(7,4) NOT NULL DEFAULT 0.5000,
    ADD COLUMN limite_emprestimo DECIMAL(15,2) NOT NULL DEFAULT 5000.00;

-- Restrições básicas para integridade financeira.
ALTER TABLE conta
    ADD CONSTRAINT chk_conta_saldo_nao_negativo CHECK (saldo >= 0),
    ADD CONSTRAINT chk_conta_taxa_nao_negativa CHECK (taxa_saque >= 0),
    ADD CONSTRAINT chk_conta_rendimento_nao_negativo CHECK (rendimento_percentual >= 0),
    ADD CONSTRAINT chk_conta_limite_nao_negativo CHECK (limite_emprestimo >= 0);

ALTER TABLE transacoes
    ADD CONSTRAINT chk_transacao_valor_positivo CHECK (valor_movimentacao > 0);

-- Não são criadas senhas para os clientes fictícios do script original.
-- Cada pessoa deve cadastrar suas próprias credenciais pelo endpoint POST /api/auth/registrar.
