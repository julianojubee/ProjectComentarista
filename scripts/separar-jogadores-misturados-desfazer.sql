-- Desfaz separar-jogadores-misturados.sql a partir do schema backup_separacao_jogadores.
-- Linha apagada ou regravada depois da separação (jogo reimportado) é deixada como está.
--   psql -d projectcomentarista -f separar-jogadores-misturados-desfazer.sql

\set ON_ERROR_STOP on
BEGIN;

DO $$
DECLARE m record; n int; voltaram int := 0; total int := 0;
BEGIN
    FOR m IN SELECT * FROM backup_separacao_jogadores.movimentos LOOP
        EXECUTE format('UPDATE public.%1$I SET %2$I = $1 WHERE id = $2 AND jogoid = $3 AND %2$I = $4', m.tabela, m.coluna)
            USING m.de, m.id, m.jogoid, m.para;
        GET DIAGNOSTICS n = ROW_COUNT;
        voltaram := voltaram + n; total := total + 1;
    END LOOP;
    RAISE NOTICE '% de % linhas voltaram', voltaram, total;
END $$;

UPDATE jogadores j SET nome = b.nome, idapi = b.idapi, dtalt = b.dtalt
    FROM backup_separacao_jogadores.jogadores b WHERE b.id = j.id AND j.id IN (21483, 47836);
INSERT INTO transferencias SELECT * FROM backup_separacao_jogadores.transferencias ON CONFLICT (id) DO NOTHING;

-- O craque da partida é recalculado pelo sistema. O cadastro do Yermán fica: outro jogo
-- pode ter passado a usá-lo.
DELETE FROM craquesdapartida WHERE jogoid IN (SELECT jogoid FROM backup_separacao_jogadores.movimentos);

DROP SCHEMA backup_separacao_jogadores CASCADE;
COMMIT;
