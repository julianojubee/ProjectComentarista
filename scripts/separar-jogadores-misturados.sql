-- Separa os jogadores que a api-football mandou com o mesmo id e que foram gravados em
-- um cadastro só (temporada 2026). Move linhas para o dono certo; as únicas exclusões são
-- 6 transferências falsas LDU <-> Libertad e os craques da partida dos jogos mexidos, que
-- são um cálculo guardado e o sistema refaz.
--
-- ENSAIO (padrão): faz tudo, mostra as contagens e desfaz.
--   psql -d projectcomentarista -f separar-jogadores-misturados.sql
-- PARA VALER:
--   psql -d projectcomentarista -v confirmar=1 -f separar-jogadores-misturados.sql
--
-- Cada linha só é movida se ainda estiver no jogo e no jogador esperados. Qualquer
-- diferença interrompe o script e nada é gravado. As linhas originais ficam no schema
-- backup_separacao_jogadores; para voltar, separar-jogadores-misturados-desfazer.sql.

\set ON_ERROR_STOP on
BEGIN;
SET LOCAL lock_timeout = '10s';

-- Falha aqui se o script já tiver rodado.
CREATE SCHEMA backup_separacao_jogadores;

-- para = -1: cadastro novo do Yermán, criado abaixo.
CREATE TABLE backup_separacao_jogadores.movimentos
    (tabela text, coluna text, id int, jogoid int, de int, para int, PRIMARY KEY (tabela, coluna, id));
INSERT INTO backup_separacao_jogadores.movimentos VALUES
    -- Richard → Melk
    ('estatisticasjogador','jogadorid',2152291,8515,22059,22079),
    ('estatisticasjogador','jogadorid',2051168,12380,22059,22079),
    ('estatisticasjogador','jogadorid',2051757,12393,22059,22079),
    ('estatisticasjogador','jogadorid',2049227,12334,22059,22079),
    ('estatisticasjogador','jogadorid',2049441,12339,22059,22079),
    ('estatisticasjogador','jogadorid',2050977,12375,22059,22079),
    ('estatisticasjogador','jogadorid',2050586,12365,22059,22079),
    ('estatisticasjogador','jogadorid',2052723,12417,22059,22079),
    ('estatisticasjogador','jogadorid',2052807,12419,22059,22079),
    ('estatisticasjogador','jogadorid',2053330,12431,22059,22079),
    ('estatisticasjogador','jogadorid',2053647,12439,22059,22079),
    ('estatisticasjogador','jogadorid',2054089,12449,22059,22079),
    ('estatisticasjogador','jogadorid',2054607,12461,22059,22079),
    ('estatisticasjogador','jogadorid',2054963,12469,22059,22079),
    ('estatisticasjogador','jogadorid',2055358,12478,22059,22079),
    ('estatisticasjogador','jogadorid',2056520,12498,22059,22079),
    ('estatisticasjogador','jogadorid',2056928,12512,22059,22079),
    ('estatisticasjogador','jogadorid',2057183,12524,22059,22079),
    ('estatisticasjogador','jogadorid',2059623,12574,22059,22079),
    ('estatisticasjogador','jogadorid',2059789,12579,22059,22079),
    ('estatisticasjogador','jogadorid',2060525,12590,22059,22079),
    ('estatisticasjogador','jogadorid',2060918,12607,22059,22079),
    ('estatisticasjogador','jogadorid',2061359,12608,22059,22079),
    ('estatisticasjogador','jogadorid',2061722,12623,22059,22079),
    ('estatisticasjogador','jogadorid',2057600,12529,22059,22079),
    ('escalacoes','jogadorid',748905,12498,22059,22079),
    ('escalacoes','jogadorid',793187,12512,22059,22079),
    ('escalacoes','jogadorid',793230,12512,22059,22079),
    ('escalacoes','jogadorid',793237,12512,22059,22079),
    ('escalacoes','jogadorid',793451,12512,22059,22079),
    ('escalacoes','jogadorid',836336,12524,22059,22079),
    ('escalacoes','jogadorid',886640,12529,22059,22079),
    ('escalacoes','jogadorid',960086,12545,22059,22079),
    ('escalacoes','jogadorid',992548,12549,22059,22079),
    ('escalacoes','jogadorid',1065884,12574,22059,22079),
    ('escalacoes','jogadorid',1109262,12579,22059,22079),
    ('escalacoes','jogadorid',1207933,12590,22059,22079),
    ('escalacoes','jogadorid',1271118,12607,22059,22079),
    ('escalacoes','jogadorid',1331157,12608,22059,22079),
    ('escalacoes','jogadorid',1353035,12623,22059,22079),
    ('gols','jogadorid',27585,12498,22059,22079),
    ('gols','jogadorid',30708,12524,22059,22079),
    ('gols','jogadorid',29043,12512,22059,22079),
    ('gols','jogadorid',32483,12529,22059,22079),
    ('assistencias','jogadorid',17578,12498,22059,22079),
    ('assistencias','jogadorid',22602,12545,22059,22079),
    ('assistencias','jogadorid',29916,12607,22059,22079),
    ('substituicoes','jogadorsaiuid',88148,12512,22059,22079),
    ('substituicoes','jogadorsaiuid',95514,12529,22059,22079),
    ('substituicoes','jogadorsaiuid',102695,12545,22059,22079),
    ('substituicoes','jogadorsaiuid',109756,12574,22059,22079),
    ('substituicoes','jogadorsaiuid',119884,12590,22059,22079),
    ('substituicoes','jogadorsaiuid',130178,12623,22059,22079),
    -- Jesús Sagredo → José Sagredo
    ('estatisticasjogador','jogadorid',2012537,8321,26001,21419),
    ('estatisticasjogador','jogadorid',2014503,8366,26001,21419),
    ('estatisticasjogador','jogadorid',2014860,8374,26001,21419),
    ('estatisticasjogador','jogadorid',1971329,8659,26001,21419),
    ('estatisticasjogador','jogadorid',1971710,8661,26001,21419),
    ('estatisticasjogador','jogadorid',2015318,8384,26001,21419),
    ('estatisticasjogador','jogadorid',2016465,8411,26001,21419),
    ('estatisticasjogador','jogadorid',1971864,10882,26001,21419),
    ('estatisticasjogador','jogadorid',1972195,10890,26001,21419),
    ('escalacoes','jogadorid',730934,8659,26001,21419),
    -- José Sagredo → Jesús Sagredo (reservas com a camisa 2 e saídas que a ESPN dá a Jesús)
    ('escalacoes','jogadorid',338547,8341,21419,26001),
    ('escalacoes','jogadorid',339693,8366,21419,26001),
    ('escalacoes','jogadorid',400487,8374,21419,26001),
    ('escalacoes','jogadorid',400579,8374,21419,26001),
    ('substituicoes','jogadorsaiuid',50164,8384,21419,26001),
    ('substituicoes','jogadorsaiuid',50406,8411,21419,26001),
    ('substituicoes','jogadorsaiuid',65941,10882,21419,26001),
    -- J. Mena → J. Diaz
    ('estatisticasjogador','jogadorid',2253647,19017,50074,49888),
    ('estatisticasjogador','jogadorid',2254078,19054,50074,49888),
    ('estatisticasjogador','jogadorid',2254603,19092,50074,49888),
    ('estatisticasjogador','jogadorid',2255126,19125,50074,49888),
    ('estatisticasjogador','jogadorid',2258739,19302,50074,49888),
    ('estatisticasjogador','jogadorid',2259409,19323,50074,49888),
    ('estatisticasjogador','jogadorid',2260339,19348,50074,49888),
    ('estatisticasjogador','jogadorid',2262485,19404,50074,49888),
    ('estatisticasjogador','jogadorid',2262864,19415,50074,49888),
    ('estatisticasjogador','jogadorid',2263176,19423,50074,49888),
    ('estatisticasjogador','jogadorid',2263536,19433,50074,49888),
    ('estatisticasjogador','jogadorid',2263951,19444,50074,49888),
    ('estatisticasjogador','jogadorid',2265395,19481,50074,49888),
    ('estatisticasjogador','jogadorid',2265909,19495,50074,49888),
    ('estatisticasjogador','jogadorid',2266403,19507,50074,49888),
    ('estatisticasjogador','jogadorid',2266653,19514,50074,49888),
    ('estatisticasjogador','jogadorid',2267409,19533,50074,49888),
    ('estatisticasjogador','jogadorid',2267694,19541,50074,49888),
    ('estatisticasjogador','jogadorid',2268119,19552,50074,49888),
    -- Y. Moreno → Yimar Parra
    ('estatisticasjogador','jogadorid',2012452,8319,21354,21391),
    ('estatisticasjogador','jogadorid',2012750,8326,21354,21391),
    ('estatisticasjogador','jogadorid',2255716,19153,21354,21391),
    ('estatisticasjogador','jogadorid',2256295,19177,21354,21391),
    ('estatisticasjogador','jogadorid',2257354,19224,21354,21391),
    ('estatisticasjogador','jogadorid',2257966,19259,21354,21391),
    ('estatisticasjogador','jogadorid',2258977,19312,21354,21391),
    ('estatisticasjogador','jogadorid',2259225,19318,21354,21391),
    ('estatisticasjogador','jogadorid',2259987,19338,21354,21391),
    ('escalacoes','jogadorid',1608774,19153,21354,21391),
    ('escalacoes','jogadorid',1609765,19177,21354,21391),
    ('escalacoes','jogadorid',1611757,19224,21354,21391),
    ('escalacoes','jogadorid',1613145,19259,21354,21391),
    ('escalacoes','jogadorid',1614502,19294,21354,21391),
    ('escalacoes','jogadorid',1615228,19312,21354,21391),
    ('escalacoes','jogadorid',1615481,19318,21354,21391),
    ('escalacoes','jogadorid',1616258,19338,21354,21391),
    ('substituicoes','jogadorentroud',152844,19177,21354,21391),
    ('substituicoes','jogadorentroud',153581,19259,21354,21391),
    ('substituicoes','jogadorentroud',154121,19318,21354,21391),
    -- C. Medina → C. M. Collazo Martinez
    ('estatisticasjogador','jogadorid',2016055,8401,21483,21991),
    ('estatisticasjogador','jogadorid',2014800,8373,21483,21991),
    ('estatisticasjogador','jogadorid',2015475,8388,21483,21991),
    -- Yerlin Quiñónez → Yermán Quiñónez (cadastro novo)
    ('estatisticasjogador','jogadorid',2275951,19604,21491,-1),
    ('estatisticasjogador','jogadorid',2276129,19733,21491,-1),
    ('estatisticasjogador','jogadorid',2276740,19747,21491,-1),
    ('estatisticasjogador','jogadorid',2277301,19760,21491,-1),
    ('estatisticasjogador','jogadorid',2277386,19763,21491,-1),
    ('estatisticasjogador','jogadorid',2277993,19777,21491,-1),
    ('estatisticasjogador','jogadorid',2278184,19781,21491,-1),
    ('estatisticasjogador','jogadorid',2278725,19794,21491,-1),
    ('estatisticasjogador','jogadorid',2278995,19800,21491,-1),
    ('estatisticasjogador','jogadorid',2279419,19810,21491,-1),
    ('estatisticasjogador','jogadorid',2279620,19814,21491,-1),
    ('estatisticasjogador','jogadorid',2280270,19829,21491,-1),
    ('estatisticasjogador','jogadorid',2280458,19834,21491,-1),
    ('estatisticasjogador','jogadorid',2281854,19866,21491,-1),
    ('escalacoes','jogadorid',1626932,19604,21491,-1),
    ('escalacoes','jogadorid',1632577,19733,21491,-1),
    ('escalacoes','jogadorid',1633220,19747,21491,-1),
    ('escalacoes','jogadorid',1633781,19760,21491,-1),
    ('escalacoes','jogadorid',1633913,19763,21491,-1),
    ('escalacoes','jogadorid',1634531,19777,21491,-1),
    ('escalacoes','jogadorid',1634706,19781,21491,-1),
    ('escalacoes','jogadorid',1635267,19794,21491,-1),
    ('escalacoes','jogadorid',1635549,19800,21491,-1),
    ('escalacoes','jogadorid',1635984,19810,21491,-1),
    ('escalacoes','jogadorid',1636165,19814,21491,-1),
    ('escalacoes','jogadorid',1636858,19829,21491,-1),
    ('escalacoes','jogadorid',1637060,19834,21491,-1),
    ('escalacoes','jogadorid',1638495,19866,21491,-1),
    ('cartoes','jogadorid',82714,19604,21491,-1),
    ('substituicoes','jogadorsaiuid',158551,19800,21491,-1),
    ('substituicoes','jogadorentroud',157900,19604,21491,-1),
    ('substituicoes','jogadorentroud',158373,19781,21491,-1),
    -- O. Demchenko → O. Naumov
    ('estatisticasjogador','jogadorid',2185513,18192,47512,47836);

-- ── Backup ──────────────────────────────────────────────────────────────────
CREATE TABLE backup_separacao_jogadores.jogadores AS
    SELECT * FROM jogadores WHERE id IN (22059,22079,26001,21419,50074,49888,21354,21391,21483,21991,21491,47512,47836);
CREATE TABLE backup_separacao_jogadores.transferencias AS
    SELECT * FROM transferencias WHERE id BETWEEN 2827 AND 2832;
CREATE TABLE backup_separacao_jogadores.craquesdapartida AS
    SELECT * FROM craquesdapartida WHERE jogoid IN (SELECT jogoid FROM backup_separacao_jogadores.movimentos);
DO $$
DECLARE t text;
BEGIN
    FOR t IN SELECT DISTINCT tabela FROM backup_separacao_jogadores.movimentos LOOP
        EXECUTE format('CREATE TABLE backup_separacao_jogadores.%1$I AS SELECT * FROM public.%1$I
            WHERE id IN (SELECT id FROM backup_separacao_jogadores.movimentos WHERE tabela = %1$L)', t);
    END LOOP;
END $$;

\echo '── Antes'
CREATE TEMP VIEW resumo AS
    SELECT j.id, j.nome, j.idapi,
           (SELECT count(*) FROM estatisticasjogador e WHERE e.jogadorid = j.id) estatisticas,
           (SELECT coalesce(sum(minutos), 0) FROM estatisticasjogador e WHERE e.jogadorid = j.id) minutos,
           (SELECT count(*) FROM (SELECT 1 FROM estatisticasjogador e WHERE e.jogadorid = j.id
                                  GROUP BY jogoid HAVING count(*) > 1) r) jogos_repetidos,
           (SELECT count(*) FROM escalacoes e WHERE e.jogadorid = j.id) escalacoes,
           (SELECT count(*) FROM gols g WHERE g.jogadorid = j.id) gols,
           (SELECT count(*) FROM assistencias a WHERE a.jogadorid = j.id) assistencias
    FROM jogadores j
    WHERE j.id IN (22059,22079,26001,21419,50074,49888,21354,21391,21483,21991,21491,47512,47836) OR j.idapi = 414453
    ORDER BY j.timeid, j.id;
SELECT * FROM resumo;

-- ── Cadastros ───────────────────────────────────────────────────────────────
INSERT INTO jogadores (nome, primeironome, ultimonome, posicao, datanascimento, numerocamisa, altura, peso,
                       nacionalidadeid, timeid, idapi, fotourl, atualizado, dtinc)
SELECT 'Yermán Quiñónez', 'Yermán', 'Quiñónez Estupiñán', 'Defensor', '2006-04-29 00:00+00', 18, 188, 75,
       y.nacionalidadeid, l.id, 414453, 'https://media.api-sports.io/football/players/414453.png', true, now()
FROM jogadores y, times l WHERE y.id = 21491 AND l.id = 515 AND l.idapi = 18762
    AND NOT EXISTS (SELECT 1 FROM jogadores WHERE idapi = 414453);

UPDATE backup_separacao_jogadores.movimentos
    SET para = (SELECT id FROM jogadores WHERE idapi = 414453) WHERE para = -1;

-- A escalação gravou o nome do Collazo em cima do nome do Medina.
UPDATE jogadores SET nome = 'C. Medina', dtalt = now()
    WHERE id = 21483 AND idapi = 409879 AND ultimonome = 'Medina Rodríguez';
UPDATE jogadores SET idapi = 627748, dtalt = now() WHERE id = 47836 AND idapi IS NULL;

-- ── Movimentos ──────────────────────────────────────────────────────────────
DO $$
DECLARE m record; n int;
BEGIN
    IF (SELECT count(*) FROM jogadores WHERE idapi = 414453 AND timeid = 515) <> 1
       OR NOT EXISTS (SELECT 1 FROM jogadores WHERE id = 21483 AND nome = 'C. Medina')
       OR NOT EXISTS (SELECT 1 FROM jogadores WHERE id = 47836 AND idapi = 627748) THEN
        RAISE EXCEPTION 'Cadastros diferentes do esperado; nada foi gravado';
    END IF;

    FOR m IN SELECT * FROM backup_separacao_jogadores.movimentos LOOP
        EXECUTE format('UPDATE public.%1$I SET %2$I = $1 WHERE id = $2 AND jogoid = $3 AND %2$I = $4', m.tabela, m.coluna)
            USING m.para, m.id, m.jogoid, m.de;
        GET DIAGNOSTICS n = ROW_COUNT;
        IF n <> 1 THEN
            RAISE EXCEPTION '% % (jogo %) não está mais com o jogador %; nada foi gravado', m.tabela, m.id, m.jogoid, m.de;
        END IF;
    END LOOP;

    DELETE FROM transferencias WHERE id BETWEEN 2827 AND 2832 AND jogadorid = 21491
        AND timeorigemid IN (370, 515) AND timedestinoid IN (370, 515);
    GET DIAGNOSTICS n = ROW_COUNT;
    IF n <> 6 THEN RAISE EXCEPTION 'Esperava 6 transferências falsas, achei %; nada foi gravado', n; END IF;

    DELETE FROM craquesdapartida WHERE jogoid IN (SELECT jogoid FROM backup_separacao_jogadores.movimentos);

    -- Ninguém pode ficar com duas estatísticas no mesmo jogo por causa da mudança.
    IF EXISTS (SELECT 1 FROM estatisticasjogador e
               JOIN (SELECT DISTINCT jogoid, para FROM backup_separacao_jogadores.movimentos
                     WHERE tabela = 'estatisticasjogador') destino ON destino.jogoid = e.jogoid AND destino.para = e.jogadorid
               GROUP BY e.jogoid, e.jogadorid HAVING count(*) > 1) THEN
        RAISE EXCEPTION 'Um destino ficou com duas estatísticas no mesmo jogo; nada foi gravado';
    END IF;
END $$;

\echo '── Depois'
SELECT * FROM resumo;
SELECT tabela, count(*) linhas_movidas FROM backup_separacao_jogadores.movimentos GROUP BY 1 ORDER BY 1;

\if :{?confirmar}
    COMMIT;
    \echo 'GRAVADO.'
\else
    ROLLBACK;
    \echo 'ENSAIO: nada foi gravado. Para valer, rode com -v confirmar=1'
\endif
