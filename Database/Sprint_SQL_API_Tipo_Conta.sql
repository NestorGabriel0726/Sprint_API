-- Segunda migração incremental da Sprint 3.
-- Execute após Sprint_SQL_API_Migration.sql. Preserva as contas já cadastradas.
USE sistema_bancario;
ALTER TABLE conta MODIFY COLUMN tipo_de_conta VARCHAR(16) NULL;
