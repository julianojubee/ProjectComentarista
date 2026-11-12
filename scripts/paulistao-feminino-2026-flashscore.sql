-- Paulistão Feminino (Paulistão F) 2026, importado do Flashscore.
-- Nem a api-football nem o FotMob cobrem o torneio; a fonte é o Flashscore
-- (de-para em ControleFutebolWeb/wwwroot/data/flashscore-paulista-feminino.json).
--
-- O que o script faz, sem depender dos ids do banco local:
--   1. cria os times Taubaté W e Mirassol W (não existem na api-football);
--   2. cria as 19 jogadoras desses dois times que aparecem nas súmulas do Flashscore
--      (chave: observacoes = 'Importada do Flashscore (id ...)');
--   3. cria a competição "Paulistão Feminino" com as fases Primeira fase / Mata-mata;
--   4. cria os 32 jogos (28 da primeira fase + 4 das quartas), chave linkdetalhes = 'flashscore:<id>'.
-- Os outros 6 times são achados pelo idapi da api-football, que é o mesmo em dev e produção.
-- Idempotente: rodar de novo não duplica nada. Aborta se algum time não for encontrado.
--
-- Rodar no servidor:
--   sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f paulistao-feminino-2026-flashscore.sql

begin;

-- Formação padrão (4-3-3). O id muda entre os bancos (20 no dev), por isso a busca
-- é pelo nome; sem 4-3-3, usa a primeira formação cadastrada.
create temp table fs_formacao on commit drop as
select coalesce((select id from formacoes where nome = '4-3-3' order by id limit 1),
                (select min(id) from formacoes)) as id;

-- 1. Times novos (mesmo padrão dos times W importados da api-football)
insert into times (nome, cidade, escudourl, idapi, corprincipal, corsecundaria, formacaopadraoid, ehselecao, heroimagemopacidade, heroimagemposicaoy)
select v.nome, 'Importado', v.escudo, 0, '#000000', '#FFFFFF', (select id from fs_formacao), false, 35, 50
from (values
    ('Taubaté W',  'https://media.api-sports.io/football/teams/10026.png'),
    ('Mirassol W', 'https://media.api-sports.io/football/teams/7848.png')
) as v(nome, escudo)
where not exists (select 1 from times t where t.nome = v.nome);

-- De-para id do Flashscore -> times.id (por idapi ou, nos dois novos, por nome)
create temp table fs_time on commit drop as
select m.fs, (select t.id from times t
              where (m.idapi is not null and t.idapi = m.idapi)
                 or (m.nome is not null and t.nome = m.nome)
              order by t.id limit 1) as timeid
from (values
    ('ObnQqNUk', 1795, null),
    ('GKpN8J07', 9981, null),
    ('GM2EGpIu', 1798, null),
    ('QNUAmMz8', 9982, null),
    ('MJMWMFRI', 1811, null),
    ('lhPk8MMq', 18728, null),
    ('Q9LkDTIK', null, 'Taubaté W'),
    ('UT7BB9u3', null, 'Mirassol W')
) as m(fs, idapi, nome);

do $$
declare faltando text;
begin
    select string_agg(fs, ', ') into faltando from fs_time where timeid is null;
    if faltando is not null then
        raise exception 'Time(s) do Flashscore sem correspondente na base: %', faltando;
    end if;
end $$;

-- 2. Jogadoras de Taubaté e Mirassol
insert into jogadores (nome, posicao, datanascimento, timeid, observacoes, atualizado, aposentado, dtinc, dtalt)
select v.nome, v.posicao, v.nasc, f.timeid, v.obs, false, false, now(), now()
from (values
    ('Q9LkDTIK', 'Jissele', 'Defensor', date '1995-01-05', 'Importada do Flashscore (id xpCVpM6M)'),
    ('Q9LkDTIK', 'Baiana', 'Goleiro', date '1987-11-23', 'Importada do Flashscore (id jqtwdfam)'),
    ('Q9LkDTIK', 'Alessandra', 'Defensor', date '2003-06-25', 'Importada do Flashscore (id M7pr6KHr)'),
    ('Q9LkDTIK', 'Andressa Lodi', 'Atacante', date '1999-12-25', 'Importada do Flashscore (id pxb6mVpT)'),
    ('Q9LkDTIK', 'Nayra Pimentinha', 'Meia', date '2002-08-09', 'Importada do Flashscore (id vLQ56Ghd)'),
    ('Q9LkDTIK', 'Alessandra Marques', 'Defensor', date '2003-03-15', 'Importada do Flashscore (id 2ReAwvad)'),
    ('Q9LkDTIK', 'Melyssa Tulha', 'Atacante', date '2007-09-12', 'Importada do Flashscore (id OUL5a8HO)'),
    ('Q9LkDTIK', 'Ana Beatriz', 'Atacante', date '2004-12-08', 'Importada do Flashscore (id jaCdBwfB)'),
    ('Q9LkDTIK', 'Kakau', 'Atacante', date '2002-10-18', 'Importada do Flashscore (id 0jJZDSkJ)'),
    ('Q9LkDTIK', 'Andressa Soares', 'Meia', date '1995-04-23', 'Importada do Flashscore (id ShcZPD1Q)'),
    ('Q9LkDTIK', 'Ingrid Buzzini', 'Defensor', date '2003-01-30', 'Importada do Flashscore (id n7D5inaE)'),
    ('Q9LkDTIK', 'Ana Rebeca', 'Defensor', date '2003-04-23', 'Importada do Flashscore (id d01gdkUF)'),
    ('Q9LkDTIK', 'Mariana Cristina Delfino Domingues', 'Defensor', date '1996-01-07', 'Importada do Flashscore (id fBqxr98j)'),
    ('Q9LkDTIK', 'Andresa Ferreira', 'Meia', date '1999-08-25', 'Importada do Flashscore (id UFhoOeq3)'),
    ('Q9LkDTIK', 'Luana Marques', 'Meia', date '1996-12-07', 'Importada do Flashscore (id Cpqmqjxi)'),
    ('Q9LkDTIK', 'Caroline Franco', 'Defensor', date '2000-09-16', 'Importada do Flashscore (id f1n2m8d5)'),
    ('UT7BB9u3', 'Giovana', 'Meia', date '1999-08-16', 'Importada do Flashscore (id raWpNV1D)'),
    ('UT7BB9u3', 'Julia Daltoe', 'Meia', date '2001-11-24', 'Importada do Flashscore (id lS8Cz5jp)'),
    ('UT7BB9u3', 'Amanda', 'Goleiro', date '1996-01-01', 'Importada do Flashscore (id 6wFl9rT0)')
) as v(fs, nome, posicao, nasc, obs)
join fs_time f on f.fs = v.fs
where not exists (select 1 from jogadores j where j.observacoes = v.obs);

-- 3. Competição e fases
insert into competicoes (nome, regiao, tipo, ehselecaonacional, toptier, logourl, zonatoporotulo, zonatopovagas, zonatopo2rotulo, zonatopo2vagas)
select 'Paulistão Feminino', 'Brasil', 'PONTOS_CORRIDOS', false, false,
       'https://static.flashscore.com/res/image/data/EaPKvuld-vmvPK3o9.png', 'Semifinal', 2, 'Quartas de final', 4
where not exists (select 1 from competicoes where nome = 'Paulistão Feminino');

insert into competicaofases (competicaoid, nome, tipo, ordem, roundspattern)
select c.id, v.nome, v.tipo, v.ordem, v.pat
from competicoes c,
     (values ('Primeira fase', 'PONTOS_CORRIDOS', 1, 'Regular Season'),
             ('Mata-mata', 'MATA_MATA', 2, 'Quarter;Semi;Final')) as v(nome, tipo, ordem, pat)
where c.nome = 'Paulistão Feminino'
  and not exists (select 1 from competicaofases f where f.competicaoid = c.id);

-- 4. Jogos
insert into jogos (rodada, data, timecasaid, placarcasa, timevisitanteid, placarvisitante, grupo, status, linkdetalhes,
                   competicaoid, temporada, formacaocasaid, formacaovisitanteid, partidaapiid, eventkey, atualizado, analisado)
select v.rodada, v.data, fc.timeid, v.pc, fv.timeid, v.pv, v.grupo, v.status, v.link,
       c.id, 2026, (select id from fs_formacao), (select id from fs_formacao), 0, 0, 0, 0
from (values
    (1, to_timestamp(1778094000), 'Q9LkDTIK', 1, 'lhPk8MMq', 1, 'Regular Season - 1', 'Finalizado', 'flashscore:fTXZdFjn'),
    (1, to_timestamp(1778101200), 'GKpN8J07', 5, 'UT7BB9u3', 0, 'Regular Season - 1', 'Finalizado', 'flashscore:bThOD4W1'),
    (1, to_timestamp(1778108400), 'ObnQqNUk', 2, 'MJMWMFRI', 1, 'Regular Season - 1', 'Finalizado', 'flashscore:CCfGFQ1k'),
    (1, to_timestamp(1778200200), 'GM2EGpIu', 1, 'QNUAmMz8', 2, 'Regular Season - 1', 'Finalizado', 'flashscore:StWsegLb'),
    (2, to_timestamp(1778785200), 'UT7BB9u3', 0, 'ObnQqNUk', 4, 'Regular Season - 2', 'Finalizado', 'flashscore:EcUkgXkB'),
    (2, to_timestamp(1778790600), 'lhPk8MMq', 0, 'GM2EGpIu', 6, 'Regular Season - 2', 'Finalizado', 'flashscore:MNXciBKN'),
    (2, to_timestamp(1778797800), 'MJMWMFRI', 0, 'GKpN8J07', 0, 'Regular Season - 2', 'Finalizado', 'flashscore:IgJTokro'),
    (3, to_timestamp(1779397200), 'ObnQqNUk', 2, 'GKpN8J07', 1, 'Regular Season - 3', 'Finalizado', 'flashscore:ALRU5AZG'),
    (3, to_timestamp(1779401700), 'GM2EGpIu', 2, 'MJMWMFRI', 2, 'Regular Season - 3', 'Finalizado', 'flashscore:GKg2m2Jk'),
    (3, to_timestamp(1779408000), 'QNUAmMz8', 0, 'lhPk8MMq', 1, 'Regular Season - 3', 'Finalizado', 'flashscore:OpcAotl2'),
    (3, to_timestamp(1780855200), 'Q9LkDTIK', 2, 'UT7BB9u3', 0, 'Regular Season - 3', 'Finalizado', 'flashscore:x8TM7W44'),
    (2, to_timestamp(1783891800), 'QNUAmMz8', 2, 'Q9LkDTIK', 1, 'Regular Season - 2', 'Finalizado', 'flashscore:p0BF9hzh'),
    (4, to_timestamp(1784242800), 'UT7BB9u3', 1, 'lhPk8MMq', 1, 'Regular Season - 4', 'Finalizado', 'flashscore:QZpAy8O8'),
    (4, to_timestamp(1784325600), 'GM2EGpIu', 1, 'ObnQqNUk', 0, 'Regular Season - 4', 'Finalizado', 'flashscore:dM7sJa8s'),
    (4, to_timestamp(1784332800), 'MJMWMFRI', 1, 'Q9LkDTIK', 0, 'Regular Season - 4', 'Finalizado', 'flashscore:AqEcFH76'),
    (4, to_timestamp(1784381400), 'GKpN8J07', 1, 'QNUAmMz8', 0, 'Regular Season - 4', 'Finalizado', 'flashscore:4nBkHwwf'),
    (5, to_timestamp(1785189600), 'QNUAmMz8', 2, 'UT7BB9u3', 0, 'Regular Season - 5', 'Finalizado', 'flashscore:EagVTGMa'),
    (5, to_timestamp(1785276000), 'lhPk8MMq', 1, 'MJMWMFRI', 1, 'Regular Season - 5', 'Finalizado', 'flashscore:A34iyaUP'),
    (5, to_timestamp(1785362400), 'GKpN8J07', 1, 'GM2EGpIu', 0, 'Regular Season - 5', 'Finalizado', 'flashscore:tneNVxhm'),
    (5, to_timestamp(1785369600), 'ObnQqNUk', 4, 'Q9LkDTIK', 2, 'Regular Season - 5', 'Finalizado', 'flashscore:rcC5DexJ'),
    (6, to_timestamp(1786482000), 'Q9LkDTIK', 0, 'GKpN8J07', 1, 'Regular Season - 6', 'Finalizado', 'flashscore:nR6xSfiC'),
    (6, to_timestamp(1786564800), 'UT7BB9u3', 1, 'GM2EGpIu', 4, 'Regular Season - 6', 'Finalizado', 'flashscore:fiApQYLO'),
    (6, to_timestamp(1786572000), 'lhPk8MMq', 0, 'ObnQqNUk', 0, 'Regular Season - 6', 'Finalizado', 'flashscore:Gvpd9qt9'),
    (6, to_timestamp(1786658400), 'QNUAmMz8', 1, 'MJMWMFRI', 0, 'Regular Season - 6', 'Finalizado', 'flashscore:A3pfpx7t'),
    (7, to_timestamp(1787779800), 'GM2EGpIu', 6, 'Q9LkDTIK', 2, 'Regular Season - 7', 'Finalizado', 'flashscore:OQjAtf65'),
    (7, to_timestamp(1787779800), 'ObnQqNUk', 3, 'QNUAmMz8', 0, 'Regular Season - 7', 'Finalizado', 'flashscore:ITm2rGyg'),
    (7, to_timestamp(1787779800), 'GKpN8J07', 4, 'lhPk8MMq', 1, 'Regular Season - 7', 'Finalizado', 'flashscore:dvkIvYzI'),
    (7, to_timestamp(1787779800), 'MJMWMFRI', 1, 'UT7BB9u3', 0, 'Regular Season - 7', 'Finalizado', 'flashscore:44hQxC5U'),
    (0, to_timestamp(1794952800), 'MJMWMFRI', null, 'QNUAmMz8', null, 'Quarter-finals', 'Agendado', 'flashscore:dSvnR2Kj'),
    (0, to_timestamp(1794960000), 'lhPk8MMq', null, 'GM2EGpIu', null, 'Quarter-finals', 'Agendado', 'flashscore:hWk8YpSG'),
    (0, to_timestamp(1795269600), 'QNUAmMz8', null, 'MJMWMFRI', null, 'Quarter-finals', 'Agendado', 'flashscore:2PRXl6Cc'),
    (0, to_timestamp(1795356000), 'GM2EGpIu', null, 'lhPk8MMq', null, 'Quarter-finals', 'Agendado', 'flashscore:0dgGWOdT')
) as v(rodada, data, casa, pc, fora, pv, grupo, status, link)
join fs_time fc on fc.fs = v.casa
join fs_time fv on fv.fs = v.fora
cross join (select id from competicoes where nome = 'Paulistão Feminino') c
where not exists (select 1 from jogos j where j.linkdetalhes = v.link);

-- Conferência
select c.id as competicao, c.nome,
       (select count(*) from competicaofases f where f.competicaoid = c.id) as fases,
       (select count(*) from jogos j where j.competicaoid = c.id) as jogos,
       (select count(*) from jogadores j where j.observacoes like 'Importada do Flashscore%') as jogadoras
from competicoes c where c.nome = 'Paulistão Feminino';

commit;
