-- Copinha Feminina (Copa São Paulo de Futebol Júnior Feminina, sub-20) 2026, importada do ogol.com.br.
-- Nem a api-football, nem o FotMob, nem o Flashscore cobrem o torneio; a fonte é a edição
-- https://www.ogol.com.br/edicao/copinha-feminina-2026/225399 (calendário e página de equipes).
--
-- O que o script faz, sem depender dos ids do banco:
--   1. cria os 20 times sub-20 ("<Clube> Sub-20 (F)", escudo do ogol). Não reaproveita os
--      times W do adulto: são outros elencos;
--   2. cria a competição "Copinha Feminina" (GRUPOS) com as fases Fase de grupos / Mata-mata;
--   3. cria os 30 jogos da fase de grupos (grupos A-E, 4 times, 3 rodadas), chave
--      linkdetalhes = 'ogol:<id da partida>'. Rodada = ordem cronológica dentro do grupo.
-- Quartas, semi e final ainda não têm confronto definido no ogol; entram depois.
-- Horários do ogol são de Brasília (-03); o banco guarda UTC.
-- Idempotente: rodar de novo não duplica nada. Aborta se algum time não for encontrado.
--
-- Rodar no servidor:
--   sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f copinha-feminina-2026-ogol.sql

begin;

-- Formação padrão (4-3-3), achada pelo nome; sem ela, a primeira cadastrada.
create temp table og_formacao on commit drop as
select coalesce((select id from formacoes where nome = '4-3-3' order by id limit 1),
                (select min(id) from formacoes)) as id;

-- De-para id da equipe no ogol -> nome e escudo
create temp table og_time_src on commit drop as
select * from (values
    ('340402', 'Aliança Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/3092_imgbank_1682694158.png'),
    ('271443', 'Atlético Mineiro Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2229_imgbank_1683623770.png'),
    ('385103', 'Ação Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/15426_imgbank.png'),
    ('271444', 'Botafogo Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2233_imgbank_1683624192.png'),
    ('329878', 'Centro Olímpico Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/58416_imgbank.png'),
    ('270085', 'Corinthians Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2234_imgbank_1683624557.png'),
    ('349474', 'Criciúma Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2237_imgbank_1769867721.png'),
    ('271449', 'Ferroviária Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/15766_imgbank_1683641345.png'),
    ('271450', 'Flamengo Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2240_imgbank_1683625259.png'),
    ('271451', 'Fluminense Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2241_imgbank_1683625242.png'),
    ('271453', 'Grêmio Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2243_imgbank_1683641036.png'),
    ('271454', 'Internacional Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2245_imgbank_1683626195.png'),
    ('329881', 'Palmeiras Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2248_imgbank_1683626314.png'),
    ('273287', 'RB Bragantino Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/3156_imgbank_1683624209.png'),
    ('271458', 'Santos Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2254_imgbank_1683626388.png'),
    ('309578', 'Sport Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2257_imgbank_1683640732.png'),
    ('271115', 'São Paulo Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2256_imgbank_1683626403.png'),
    ('385106', 'Tarumã Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/62318_imgbank_1682694286.png'),
    ('223774', 'Vasco Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2258_imgbank_1683640645.png'),
    ('301698', 'Vitória Sub-20 (F)', 'https://www.ogol.com.br/img/logos/equipas/2259_imgbank_1683640658.png')
) as v(og, nome, escudo);

-- 1. Times
insert into times (nome, cidade, escudourl, idapi, corprincipal, corsecundaria, formacaopadraoid, ehselecao, heroimagemopacidade, heroimagemposicaoy)
select v.nome, 'Importado', v.escudo, 0, '#000000', '#FFFFFF', (select id from og_formacao), false, 35, 50
from og_time_src v
where not exists (select 1 from times t where t.nome = v.nome);

create temp table og_time on commit drop as
select s.og, (select t.id from times t where t.nome = s.nome order by t.id limit 1) as timeid
from og_time_src s;

do $$
declare faltando text;
begin
    select string_agg(og, ', ') into faltando from og_time where timeid is null;
    if faltando is not null then
        raise exception 'Time(s) do ogol sem correspondente na base: %', faltando;
    end if;
end $$;

-- 2. Competição e fases
insert into competicoes (nome, regiao, tipo, ehselecaonacional, toptier, logourl, criteriosdesempate)
select 'Copinha Feminina', 'Brasil', 'GRUPOS', false, false,
       'https://www.ogol.com.br/img/logos/edicoes/180173_imgbank_.png',
       'VITORIAS;SALDO_GOLS;GOLS_PRO;CONFRONTO_DIRETO;CARTOES_VERMELHOS;CARTOES_AMARELOS;SORTEIO'
where not exists (select 1 from competicoes where nome = 'Copinha Feminina');

insert into competicaofases (competicaoid, nome, tipo, ordem, roundspattern)
select c.id, v.nome, v.tipo, v.ordem, v.pat
from competicoes c,
     (values ('Fase de grupos', 'GRUPOS', 1, 'Group'),
             ('Mata-mata', 'MATA_MATA', 2, 'Quarter;Semi;Final')) as v(nome, tipo, ordem, pat)
where c.nome = 'Copinha Feminina'
  and not exists (select 1 from competicaofases f where f.competicaoid = c.id);

-- 3. Jogos
insert into jogos (rodada, data, timecasaid, placarcasa, timevisitanteid, placarvisitante, grupo, status, linkdetalhes,
                   competicaoid, temporada, formacaocasaid, formacaovisitanteid, partidaapiid, eventkey, atualizado, analisado)
select v.rodada, v.data, fc.timeid, null, fv.timeid, null, v.grupo, 'Agendado', v.link,
       c.id, 2026, (select id from og_formacao), (select id from og_formacao), 0, 0, 0, 0
from (values
    (1, timestamptz '2026-11-24 19:00:00-03', '271450', '223774', 'Group A', 'ogol:12830459'),  -- Flamengo x Vasco
    (1, timestamptz '2026-11-24 21:30:00-03', '329881', '385106', 'Group A', 'ogol:12830460'),  -- Palmeiras x Tarumã
    (2, timestamptz '2026-11-27 18:00:00-03', '329881', '223774', 'Group A', 'ogol:12830461'),  -- Palmeiras x Vasco
    (2, timestamptz '2026-11-27 21:00:00-03', '385106', '271450', 'Group A', 'ogol:12830462'),  -- Tarumã x Flamengo
    (3, timestamptz '2026-11-30 18:00:00-03', '223774', '385106', 'Group A', 'ogol:12830463'),  -- Vasco x Tarumã
    (3, timestamptz '2026-11-30 21:00:00-03', '329881', '271450', 'Group A', 'ogol:12830464'),  -- Palmeiras x Flamengo
    (1, timestamptz '2026-11-25 11:00:00-03', '273287', '271443', 'Group B', 'ogol:12830465'),  -- RB Bragantino x Atlético Mineiro
    (1, timestamptz '2026-11-25 15:00:00-03', '270085', '385103', 'Group B', 'ogol:12830466'),  -- Corinthians x Ação
    (2, timestamptz '2026-11-28 11:00:00-03', '385103', '273287', 'Group B', 'ogol:12830467'),  -- Ação x RB Bragantino
    (2, timestamptz '2026-11-28 15:00:00-03', '270085', '271443', 'Group B', 'ogol:12830468'),  -- Corinthians x Atlético Mineiro
    (3, timestamptz '2026-12-01 11:00:00-03', '271443', '385103', 'Group B', 'ogol:12830469'),  -- Atlético Mineiro x Ação
    (3, timestamptz '2026-12-01 15:00:00-03', '270085', '273287', 'Group B', 'ogol:12830470'),  -- Corinthians x RB Bragantino
    (1, timestamptz '2026-11-24 16:00:00-03', '329878', '271453', 'Group C', 'ogol:12830471'),  -- Centro Olímpico x Grêmio
    (1, timestamptz '2026-11-24 20:00:00-03', '271449', '340402', 'Group C', 'ogol:12830472'),  -- Ferroviária x Aliança
    (2, timestamptz '2026-11-27 16:00:00-03', '340402', '329878', 'Group C', 'ogol:12830473'),  -- Aliança x Centro Olímpico
    (2, timestamptz '2026-11-27 20:00:00-03', '271449', '271453', 'Group C', 'ogol:12830474'),  -- Ferroviária x Grêmio
    (3, timestamptz '2026-11-30 16:00:00-03', '271453', '340402', 'Group C', 'ogol:12830475'),  -- Grêmio x Aliança
    (3, timestamptz '2026-11-30 20:00:00-03', '271449', '329878', 'Group C', 'ogol:12830476'),  -- Ferroviária x Centro Olímpico
    (1, timestamptz '2026-11-24 11:00:00-03', '271115', '349474', 'Group D', 'ogol:12830477'),  -- São Paulo x Criciúma
    (1, timestamptz '2026-11-24 15:00:00-03', '271451', '301698', 'Group D', 'ogol:12830478'),  -- Fluminense x Vitória
    (2, timestamptz '2026-11-27 11:00:00-03', '349474', '271451', 'Group D', 'ogol:12830479'),  -- Criciúma x Fluminense
    (2, timestamptz '2026-11-27 15:00:00-03', '271115', '301698', 'Group D', 'ogol:12830480'),  -- São Paulo x Vitória
    (3, timestamptz '2026-11-30 11:00:00-03', '301698', '349474', 'Group D', 'ogol:12830481'),  -- Vitória x Criciúma
    (3, timestamptz '2026-11-30 15:00:00-03', '271115', '271451', 'Group D', 'ogol:12830482'),  -- São Paulo x Fluminense
    (1, timestamptz '2026-11-25 18:00:00-03', '271458', '309578', 'Group E', 'ogol:12830483'),  -- Santos x Sport
    (1, timestamptz '2026-11-25 21:00:00-03', '271444', '271454', 'Group E', 'ogol:12830484'),  -- Botafogo x Internacional
    (2, timestamptz '2026-11-28 11:00:00-03', '271458', '271454', 'Group E', 'ogol:12830485'),  -- Santos x Internacional
    (2, timestamptz '2026-11-28 15:00:00-03', '309578', '271444', 'Group E', 'ogol:12830486'),  -- Sport x Botafogo
    (3, timestamptz '2026-12-01 17:00:00-03', '271454', '309578', 'Group E', 'ogol:12830487'),  -- Internacional x Sport
    (3, timestamptz '2026-12-01 21:00:00-03', '271458', '271444', 'Group E', 'ogol:12830488')  -- Santos x Botafogo
) as v(rodada, data, casa, fora, grupo, link)
join og_time fc on fc.og = v.casa
join og_time fv on fv.og = v.fora
cross join (select id from competicoes where nome = 'Copinha Feminina') c
where not exists (select 1 from jogos j where j.linkdetalhes = v.link);

-- Conferência
select c.id as competicao, c.nome,
       (select count(*) from competicaofases f where f.competicaoid = c.id) as fases,
       (select count(*) from jogos j where j.competicaoid = c.id) as jogos,
       (select count(distinct x.t) from jogos j cross join lateral (values (j.timecasaid), (j.timevisitanteid)) x(t)
         where j.competicaoid = c.id) as times
from competicoes c where c.nome = 'Copinha Feminina';

commit;
