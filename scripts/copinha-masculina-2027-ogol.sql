-- Copinha (Copa São Paulo de Futebol Júnior, sub-20 masculina) 2027, importada do ogol.com.br.
-- Mesmo caminho da feminina (copinha-feminina-2026-ogol.sql). A tabela oficial da FPF
-- (futebolpaulista.com.br/Competicoes/Tabela.aspx) fica atrás da verificação anti-robô do
-- Cloudflare; o ogol publica os mesmos jogos:
-- https://www.ogol.com.br/edicao/copinha-2027/229489 (calendário e página de equipes).
--
-- O que o script faz, sem depender dos ids do banco:
--   1. cria os 128 times sub-20 ("<Clube> Sub-20", escudo do ogol). Não reaproveita o
--      time profissional: é outro elenco;
--   2. cria a competição "Copinha" (GRUPOS) com as fases Fase de grupos / Mata-mata;
--   3. cria os 192 jogos da fase de grupos (32 grupos, 4 times, 3 rodadas), chave
--      linkdetalhes = 'ogol:<id da partida>'. Rodada = ordem cronológica dentro do grupo.
--      O grupo leva zero à esquerda ('Group 01') porque as telas ordenam pelo texto.
-- O mata-mata entra pelo copinha-masculina-ogol-sync.py, conforme os confrontos saem.
-- Horários do ogol são de Brasília (-03); o banco guarda UTC.
-- Idempotente: rodar de novo não duplica nada. Aborta se algum time não for encontrado.
--
-- Rodar no servidor:
--   sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f copinha-masculina-2027-ogol.sql

begin;

-- Formação padrão (4-3-3), achada pelo nome; sem ela, a primeira cadastrada.
create temp table og_formacao on commit drop as
select coalesce((select id from formacoes where nome = '4-3-3' order by id limit 1),
                (select min(id) from formacoes)) as id;

-- De-para id da equipe no ogol -> nome e escudo
create temp table og_time_src on commit drop as
select * from (values
    ('322216', 'Amadense Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3095_imgbank.png'),
    ('36886', 'America-RJ Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2228_imgbank_1736778945.png'),
    ('26870', 'América Mineiro Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2227_imgbank_1683561378.png'),
    ('85696', 'América-RN Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2616_imgbank_1683641612.png'),
    ('48415', 'América-SP Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3106_imgbank_1673278928.png'),
    ('293136', 'Araucária EC Sub-20', 'https://www.ogol.com.br/img/logos/equipas/73/238973_logo_araucaria_ec_20260219155212.png'),
    ('37454', 'Athletic-MG Sub-20', 'https://www.ogol.com.br/img/logos/equipas/233398_imgbank_1683623794.png'),
    ('41599', 'Atlético Goianiense Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3129_imgbank_1683561362.png'),
    ('278995', 'Atlético Guaratinguetá Sub-20', 'https://www.ogol.com.br/img/logos/equipas/270737_imgbank_1672763689.png'),
    ('27015', 'Atlético Mineiro Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2229_imgbank_1683623770.png'),
    ('36428', 'Avaí Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2615_imgbank_1683623754.png'),
    ('31184', 'Bahia Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2231_imgbank_1683640771.png'),
    ('27274', 'Bangu Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2232_imgbank.png'),
    ('92993', 'Barra-SC Sub-20', 'https://www.ogol.com.br/img/logos/equipas/92879_imgbank_1675262365.png'),
    ('297529', 'Batalhão Sub-20', 'https://www.ogol.com.br/img/logos/equipas/222466_imgbank_1720088805.png'),
    ('27004', 'Botafogo Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2233_imgbank_1683624192.png'),
    ('34261', 'Botafogo-SP Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3154_imgbank_1685113109.png'),
    ('38634', 'Brasiliense Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2617_imgbank_1683641629.png'),
    ('84013', 'CA Votuporanguense Sub-20', 'https://www.ogol.com.br/img/logos/equipas/46627_imgbank_1720090582.png'),
    ('38725', 'CRB Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3213_imgbank_1683649441.png'),
    ('58444', 'CSA Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3217_imgbank_1683649471.png'),
    ('58446', 'CSE Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3218_imgbank_1717166526.png'),
    ('261265', 'Camaçariense Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3169_imgbank_1790363234.png'),
    ('324161', 'Campo Grande-MS Sub-20', 'https://www.ogol.com.br/img/logos/equipas/36597_imgbank_1749112523.png'),
    ('237395', 'Canaã Sub-20', 'https://www.ogol.com.br/img/logos/equipas/237394_imgbank.png'),
    ('244653', 'Capitão Poço Sub-20', 'https://www.ogol.com.br/img/logos/equipas/244652_imgbank_1735908006.png'),
    ('36275', 'Capivariano Sub-20', 'https://www.ogol.com.br/img/logos/equipas/24587_imgbank_1678203127.png'),
    ('50944', 'Ceará Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3183_imgbank_1683624503.png'),
    ('345872', 'Centro Olímpico Sub-20', 'https://www.ogol.com.br/img/logos/equipas/58416_imgbank.png'),
    ('274372', 'Cerrado EC Sub-20', 'https://www.ogol.com.br/img/logos/equipas/99/263499_logo_cerrado_ec.png'),
    ('60537', 'Chapecoense Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3195_imgbank_1683642012.png'),
    ('93630', 'Coimbra-MG Sub-20', 'https://www.ogol.com.br/img/logos/equipas/44130_imgbank_1741860719.png'),
    ('43169', 'Comercial Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3202_imgbank.png'),
    ('271108', 'Comercial Tietê Sub-20', 'https://www.ogol.com.br/img/logos/equipas/95587_imgbank_1704206617.png'),
    ('27018', 'Corinthians Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2234_imgbank_1683624557.png'),
    ('31824', 'Coritiba Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2235_imgbank_1683624576.png'),
    ('299459', 'Cosmopolitano Sub-20', 'https://www.ogol.com.br/img/logos/equipas/58/299458_logo_20251126034606_cosmopolitano.jpg'),
    ('31189', 'Criciúma Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2237_imgbank_1769867721.png'),
    ('27021', 'Cruzeiro Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2236_imgbank_1683640822.png'),
    ('38723', 'Cuiabá Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3220_imgbank_1683624743.png'),
    ('34452', 'EC São Bernardo Sub-20', 'https://www.ogol.com.br/img/logos/equipas/34451_imgbank_1677672935.png'),
    ('331655', 'EC Tailândia Sub-20', 'https://www.ogol.com.br/img/logos/equipas/54/331654_logo_20250901181917_ec_tailandia.png'),
    ('83768', 'EC Água Santa Sub-20', 'https://www.ogol.com.br/img/logos/equipas/71236_imgbank.png'),
    ('271668', 'FC Cascavel Sub-20', 'https://www.ogol.com.br/img/logos/equipas/43195_imgbank_1683624765.png'),
    ('102412', 'Fast Clube Sub-20', 'https://www.ogol.com.br/img/logos/equipas/9781_imgbank.png'),
    ('34108', 'Ferroviária Sub-20', 'https://www.ogol.com.br/img/logos/equipas/15766_imgbank_1683641345.png'),
    ('34272', 'Flamengo-SP Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3245_imgbank_1673279605.png'),
    ('27025', 'Fluminense Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2241_imgbank_1683625242.png'),
    ('58451', 'Fluminense de Feira Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3247_imgbank.png'),
    ('248814', 'Fluminense-PI Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3248_imgbank_1685115207.png'),
    ('58110', 'Fortaleza Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2239_imgbank_1683625223.png'),
    ('84014', 'Francana Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3251_imgbank_1720090224.png'),
    ('100028', 'GAS Sub-20', 'https://www.ogol.com.br/img/logos/equipas/15721_imgbank_1709307996.png'),
    ('31192', 'Goiás Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2244_imgbank_1683712215.png'),
    ('27012', 'Grêmio Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2243_imgbank_1683641036.png'),
    ('60195', 'Grêmio Novorizontino Sub-20', 'https://www.ogol.com.br/img/logos/equipas/24836_imgbank_1683641304.png'),
    ('94297', 'Grêmio Prudente Sub-20', 'https://www.ogol.com.br/img/logos/equipas/70976_imgbank_1677672988.png'),
    ('233757', 'Grêmio São-Carlense Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3472_imgbank_1673279971.png'),
    ('31183', 'Guarani Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2242_imgbank_1683641006.png'),
    ('332285', 'I9 FC Sub-20', 'https://www.ogol.com.br/img/logos/equipas/63/262963_logo_20251224140421_i9_fc.png'),
    ('262229', 'Ibrachina FC Sub-20', 'https://www.ogol.com.br/img/logos/equipas/262228_imgbank.png'),
    ('103157', 'Independência-AC Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3287_imgbank_1673278511.png'),
    ('26825', 'Internacional Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2245_imgbank_1683626195.png'),
    ('60118', 'Itabaiana Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3301_imgbank_1717167706.png'),
    ('347087', 'Itaquaquecetuba Athletico Sub-20', 'https://www.ogol.com.br/img/logos/equipas/341429_imgbank_1743758509.png'),
    ('43683', 'Ituano Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2543_imgbank_1683641599.png'),
    ('84959', 'Ji-Paraná Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3316_imgbank_1675252653.png'),
    ('36269', 'José Bonifácio Sub-20', 'https://www.ogol.com.br/img/logos/equipas/75/24575_logo_jose_bonifacio_20260421164130.png'),
    ('27035', 'Juventude Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2246_imgbank_1683626208.png'),
    ('255588', 'Juventude-MA Sub-20', 'https://www.ogol.com.br/img/logos/equipas/45471_imgbank.png'),
    ('34264', 'Juventus-SP Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3321_imgbank_1677166858.png'),
    ('262339', 'Macapá Sub-20', 'https://www.ogol.com.br/img/logos/equipas/15303_imgbank_1709044424.png'),
    ('27265', 'Madureira Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3332_imgbank.png'),
    ('360436', 'Meia Noite Sub-20', 'https://www.ogol.com.br/img/logos/equipas/384097_imgbank_1767346446.png'),
    ('44049', 'Mirassol Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3348_imgbank_1685113760.png'),
    ('327569', 'Monte Roraima Sub-20', 'https://www.ogol.com.br/img/logos/equipas/310788_imgbank_1707923235.png'),
    ('34277', 'Nacional-SP Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3360_imgbank.png'),
    ('59709', 'Noroeste Sub-20', 'https://www.ogol.com.br/img/logos/equipas/7402_imgbank_1722521700.png'),
    ('31187', 'Náutico Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2247_imgbank_1683641068.png'),
    ('34103', 'Olímpia Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3370_imgbank.png'),
    ('60124', 'Olímpico Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3372_imgbank_1720089083.png'),
    ('34289', 'Osasco Sporting Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3368_imgbank_1783682040.png'),
    ('31182', 'Palmeiras Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2248_imgbank_1683626314.png'),
    ('271671', 'Patriotas-PR Sub-20', 'https://www.ogol.com.br/img/logos/equipas/261392_imgbank_1704206846.png'),
    ('332103', 'Paulinense Sub-20', 'https://www.ogol.com.br/img/logos/equipas/01/332101_logo_20260713200655_paulinense.png'),
    ('272058', 'Paulistano-MT Sub-20', 'https://www.ogol.com.br/img/logos/equipas/89/271089_logo_paulistano_mt_20260817172537.png'),
    ('50935', 'Paysandu Sub-20', 'https://www.ogol.com.br/img/logos/equipas/8920_imgbank_1685114299.png'),
    ('115453', 'Pinheiro-MA Sub-20', 'https://www.ogol.com.br/img/logos/equipas/111171_imgbank.png'),
    ('43685', 'Ponte Preta Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2251_imgbank_1683641091.png'),
    ('264032', 'Porto Vitória Sub-20', 'https://www.ogol.com.br/img/logos/equipas/102019_imgbank.png'),
    ('34267', 'Portuguesa Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2252_imgbank.png'),
    ('34274', 'Portuguesa Santista Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3406_imgbank_1677167050.png'),
    ('326826', 'QFC Sub-20', 'https://www.ogol.com.br/img/logos/equipas/00/322400_logo_20240522200712_qfc.png'),
    ('349320', 'Quixadá Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3418_imgbank.png'),
    ('34143', 'RB Bragantino Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3156_imgbank_1683624209.png'),
    ('365776', 'Real Soccer Sub-20', 'https://www.ogol.com.br/img/logos/equipas/40/317040_logo_20240322114632_real_soccer.png'),
    ('314084', 'Referência FC Sub-20', 'https://www.ogol.com.br/img/logos/equipas/270739_imgbank.png'),
    ('78683', 'Remo Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3423_imgbank_1683707910.png'),
    ('243009', 'Retrô FC Sub-20', 'https://www.ogol.com.br/img/logos/equipas/240756_imgbank_1683626367.png'),
    ('58753', 'Rio Branco-ES Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3426_imgbank_1793610742.png'),
    ('327020', 'Rio Grande SAF Sub-20', 'https://www.ogol.com.br/img/logos/equipas/19/327019_logo_20260528200808_rio_grande_saf.png'),
    ('59499', 'Sampaio Corrêa-RJ Sub-20', 'https://www.ogol.com.br/img/logos/equipas/39453_imgbank.png'),
    ('59978', 'Santa Cruz Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2253_imgbank_1683641104.png'),
    ('34270', 'Santo André Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3452_imgbank_1683707986.png'),
    ('31186', 'Santos Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2254_imgbank_1683626388.png'),
    ('55038', 'Sertãozinho Sub-20', 'https://www.ogol.com.br/img/logos/equipas/8513_imgbank.png'),
    ('299295', 'Sfera FC Sub-20', 'https://www.ogol.com.br/img/logos/equipas/286989_imgbank_1704206757.png'),
    ('270993', 'Sobradinho Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3481_imgbank_1712575916.png'),
    ('38477', 'Sport Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2257_imgbank_1683640732.png'),
    ('34268', 'São Bernardo Sub-20', 'https://www.ogol.com.br/img/logos/equipas/15771_imgbank_1685114451.png'),
    ('34263', 'São José Sub-20', 'https://www.ogol.com.br/img/logos/equipas/9638_imgbank_1742379947.png'),
    ('38488', 'São José-RS Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3463_imgbank_1683708123.png'),
    ('26824', 'São Paulo Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2256_imgbank_1683626403.png'),
    ('58427', 'São Paulo-AP Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3467_imgbank_1709044889.png'),
    ('36291', 'Taubaté Sub-20', 'https://www.ogol.com.br/img/logos/equipas/8240_imgbank.png'),
    ('388050', 'Terceiro Milênio Sub-20', 'https://www.ogol.com.br/img/logos/equipas/341425_imgbank_1743758218.png'),
    ('229345', 'Tirol Sub-20', 'https://www.ogol.com.br/img/logos/equipas/228854_imgbank_1677771997.png'),
    ('295737', 'Treze Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3499_imgbank_1719413378.png'),
    ('298283', 'União Atlético Sub-20', 'https://www.ogol.com.br/img/logos/equipas/276477_imgbank_1675770299.png'),
    ('34283', 'União Mogi Sub-20', 'https://www.ogol.com.br/img/logos/equipas/17483_imgbank.png'),
    ('55042', 'União São João Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3518_imgbank.png'),
    ('248816', 'União-MS Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3510_imgbank.png'),
    ('101298', 'VOCEM Sub-20', 'https://www.ogol.com.br/img/logos/equipas/91126_imgbank_1673279726.png'),
    ('27266', 'Vasco Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2258_imgbank_1683640645.png'),
    ('27009', 'Vila Nova Sub-20', 'https://www.ogol.com.br/img/logos/equipas/3532_imgbank_1683709133.png'),
    ('27029', 'Vitória Sub-20', 'https://www.ogol.com.br/img/logos/equipas/2259_imgbank_1683640658.png'),
    ('34109', 'XV de Jaú Sub-20', 'https://www.ogol.com.br/img/logos/equipas/16131_imgbank.png'),
    ('34262', 'XV de Piracicaba Sub-20', 'https://www.ogol.com.br/img/logos/equipas/8229_imgbank_1685115641.png')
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
select 'Copinha', 'Brasil', 'GRUPOS', false, false,
       'https://www.ogol.com.br/img/logos/edicoes/161104_imgbank_.png',
       'VITORIAS;SALDO_GOLS;GOLS_PRO;CONFRONTO_DIRETO;CARTOES_VERMELHOS;CARTOES_AMARELOS;SORTEIO'
where not exists (select 1 from competicoes where nome = 'Copinha');

insert into competicaofases (competicaoid, nome, tipo, ordem, roundspattern)
select c.id, v.nome, v.tipo, v.ordem, v.pat
from competicoes c,
     (values ('Fase de grupos', 'GRUPOS', 1, 'Group'),
             ('Mata-mata', 'MATA_MATA', 2, 'Round of;Quarter;Semi;Final')) as v(nome, tipo, ordem, pat)
where c.nome = 'Copinha'
  and not exists (select 1 from competicaofases f where f.competicaoid = c.id);

-- 3. Jogos
insert into jogos (rodada, data, timecasaid, placarcasa, timevisitanteid, placarvisitante, grupo, status, linkdetalhes,
                   competicaoid, temporada, formacaocasaid, formacaovisitanteid, partidaapiid, eventkey, atualizado, analisado)
select v.rodada, v.data, fc.timeid, null, fv.timeid, null, v.grupo, 'Agendado', v.link,
       c.id, 2027, (select id from og_formacao), (select id from og_formacao), 0, 0, 0, 0
from (values
    (1, timestamptz '2027-01-03 16:00:00-03', '84013', '272058', 'Group 01', 'ogol:12927041'),  -- CA Votuporanguense x Paulistano-MT
    (1, timestamptz '2027-01-03 18:15:00-03', '58110', '44049', 'Group 01', 'ogol:12927042'),  -- Fortaleza x Mirassol
    (2, timestamptz '2027-01-06 18:45:00-03', '84013', '44049', 'Group 01', 'ogol:12927043'),  -- CA Votuporanguense x Mirassol
    (2, timestamptz '2027-01-06 21:00:00-03', '272058', '58110', 'Group 01', 'ogol:12927044'),  -- Paulistano-MT x Fortaleza
    (3, timestamptz '2027-01-09 16:00:00-03', '44049', '272058', 'Group 01', 'ogol:12927045'),  -- Mirassol x Paulistano-MT
    (3, timestamptz '2027-01-09 18:15:00-03', '84013', '58110', 'Group 01', 'ogol:12927046'),  -- CA Votuporanguense x Fortaleza
    (1, timestamptz '2027-01-03 12:45:00-03', '36269', '60124', 'Group 02', 'ogol:12927047'),  -- José Bonifácio x Olímpico
    (1, timestamptz '2027-01-03 15:00:00-03', '36886', '31183', 'Group 02', 'ogol:12927048'),  -- America-RJ x Guarani
    (2, timestamptz '2027-01-06 08:45:00-03', '36269', '31183', 'Group 02', 'ogol:12927049'),  -- José Bonifácio x Guarani
    (2, timestamptz '2027-01-06 11:00:00-03', '60124', '36886', 'Group 02', 'ogol:12927050'),  -- Olímpico x America-RJ
    (3, timestamptz '2027-01-09 12:45:00-03', '31183', '60124', 'Group 02', 'ogol:12927051'),  -- Guarani x Olímpico
    (3, timestamptz '2027-01-09 15:00:00-03', '36269', '36886', 'Group 02', 'ogol:12927052'),  -- José Bonifácio x America-RJ
    (1, timestamptz '2027-01-02 12:45:00-03', '48415', '37454', 'Group 03', 'ogol:12927053'),  -- América-SP x Athletic-MG
    (1, timestamptz '2027-01-02 15:00:00-03', '27012', '293136', 'Group 03', 'ogol:12927054'),  -- Grêmio x Araucária EC
    (2, timestamptz '2027-01-05 08:45:00-03', '48415', '293136', 'Group 03', 'ogol:12927055'),  -- América-SP x Araucária EC
    (2, timestamptz '2027-01-05 11:00:00-03', '37454', '27012', 'Group 03', 'ogol:12927056'),  -- Athletic-MG x Grêmio
    (3, timestamptz '2027-01-08 08:45:00-03', '293136', '37454', 'Group 03', 'ogol:12927057'),  -- Araucária EC x Athletic-MG
    (3, timestamptz '2027-01-08 11:00:00-03', '48415', '27012', 'Group 03', 'ogol:12927058'),  -- América-SP x Grêmio
    (1, timestamptz '2027-01-03 17:45:00-03', '34103', '255588', 'Group 04', 'ogol:12927059'),  -- Olímpia x Juventude-MA
    (1, timestamptz '2027-01-03 20:00:00-03', '31192', '34143', 'Group 04', 'ogol:12927060'),  -- Goiás x RB Bragantino
    (2, timestamptz '2027-01-06 16:45:00-03', '255588', '31192', 'Group 04', 'ogol:12927061'),  -- Juventude-MA x Goiás
    (2, timestamptz '2027-01-06 19:00:00-03', '34103', '34143', 'Group 04', 'ogol:12927062'),  -- Olímpia x RB Bragantino
    (3, timestamptz '2027-01-09 18:45:00-03', '34143', '255588', 'Group 04', 'ogol:12927063'),  -- RB Bragantino x Juventude-MA
    (3, timestamptz '2027-01-09 21:00:00-03', '34103', '31192', 'Group 04', 'ogol:12927064'),  -- Olímpia x Goiás
    (1, timestamptz '2027-01-03 16:00:00-03', '27029', '58444', 'Group 05', 'ogol:12927065'),  -- Vitória x CSA
    (1, timestamptz '2027-01-03 18:15:00-03', '101298', '248814', 'Group 05', 'ogol:12927066'),  -- VOCEM x Fluminense-PI
    (2, timestamptz '2027-01-06 16:00:00-03', '101298', '58444', 'Group 05', 'ogol:12927067'),  -- VOCEM x CSA
    (2, timestamptz '2027-01-06 18:45:00-03', '248814', '27029', 'Group 05', 'ogol:12927068'),  -- Fluminense-PI x Vitória
    (3, timestamptz '2027-01-09 16:00:00-03', '58444', '248814', 'Group 05', 'ogol:12927069'),  -- CSA x Fluminense-PI
    (3, timestamptz '2027-01-09 18:15:00-03', '101298', '27029', 'Group 05', 'ogol:12927070'),  -- VOCEM x Vitória
    (1, timestamptz '2027-01-03 15:00:00-03', '60537', '27274', 'Group 06', 'ogol:12927071'),  -- Chapecoense x Bangu
    (1, timestamptz '2027-01-03 17:15:00-03', '94297', '58753', 'Group 06', 'ogol:12927072'),  -- Grêmio Prudente x Rio Branco-ES
    (2, timestamptz '2027-01-06 18:45:00-03', '94297', '27274', 'Group 06', 'ogol:12927073'),  -- Grêmio Prudente x Bangu
    (2, timestamptz '2027-01-06 21:00:00-03', '58753', '60537', 'Group 06', 'ogol:12927074'),  -- Rio Branco-ES x Chapecoense
    (3, timestamptz '2027-01-09 15:00:00-03', '27274', '58753', 'Group 06', 'ogol:12927075'),  -- Bangu x Rio Branco-ES
    (3, timestamptz '2027-01-09 17:15:00-03', '94297', '60537', 'Group 06', 'ogol:12927076'),  -- Grêmio Prudente x Chapecoense
    (1, timestamptz '2027-01-03 15:00:00-03', '314084', '327569', 'Group 07', 'ogol:12927077'),  -- Referência FC x Monte Roraima
    (1, timestamptz '2027-01-03 17:15:00-03', '85696', '55038', 'Group 07', 'ogol:12927078'),  -- América-RN x Sertãozinho
    (2, timestamptz '2027-01-06 16:45:00-03', '314084', '55038', 'Group 07', 'ogol:12927079'),  -- Referência FC x Sertãozinho
    (2, timestamptz '2027-01-06 19:00:00-03', '327569', '85696', 'Group 07', 'ogol:12927080'),  -- Monte Roraima x América-RN
    (3, timestamptz '2027-01-09 15:00:00-03', '55038', '327569', 'Group 07', 'ogol:12927081'),  -- Sertãozinho x Monte Roraima
    (3, timestamptz '2027-01-09 17:15:00-03', '314084', '85696', 'Group 07', 'ogol:12927082'),  -- Referência FC x América-RN
    (1, timestamptz '2027-01-03 08:45:00-03', '365776', '229345', 'Group 08', 'ogol:12927083'),  -- Real Soccer x Tirol
    (1, timestamptz '2027-01-03 11:00:00-03', '27018', '274372', 'Group 08', 'ogol:12927084'),  -- Corinthians x Cerrado EC
    (2, timestamptz '2027-01-06 18:45:00-03', '365776', '274372', 'Group 08', 'ogol:12927085'),  -- Real Soccer x Cerrado EC
    (2, timestamptz '2027-01-06 21:00:00-03', '229345', '27018', 'Group 08', 'ogol:12927086'),  -- Tirol x Corinthians
    (3, timestamptz '2027-01-09 10:00:00-03', '365776', '27018', 'Group 08', 'ogol:12927087'),  -- Real Soccer x Corinthians
    (3, timestamptz '2027-01-09 12:45:00-03', '274372', '229345', 'Group 08', 'ogol:12927088'),  -- Cerrado EC x Tirol
    (1, timestamptz '2027-01-02 19:00:00-03', '27015', '43685', 'Group 09', 'ogol:12927089'),  -- Atlético Mineiro x Ponte Preta
    (1, timestamptz '2027-01-02 21:15:00-03', '84014', '298283', 'Group 09', 'ogol:12927090'),  -- Francana x União Atlético
    (2, timestamptz '2027-01-05 18:45:00-03', '298283', '27015', 'Group 09', 'ogol:12927091'),  -- União Atlético x Atlético Mineiro
    (2, timestamptz '2027-01-05 21:00:00-03', '84014', '43685', 'Group 09', 'ogol:12927092'),  -- Francana x Ponte Preta
    (3, timestamptz '2027-01-08 18:00:00-03', '43685', '298283', 'Group 09', 'ogol:12927093'),  -- Ponte Preta x União Atlético
    (3, timestamptz '2027-01-08 20:15:00-03', '84014', '27015', 'Group 09', 'ogol:12927094'),  -- Francana x Atlético Mineiro
    (1, timestamptz '2027-01-03 12:45:00-03', '360436', '58446', 'Group 10', 'ogol:12927095'),  -- Meia Noite x CSE
    (1, timestamptz '2027-01-03 15:00:00-03', '38723', '93630', 'Group 10', 'ogol:12927096'),  -- Cuiabá x Coimbra-MG
    (2, timestamptz '2027-01-06 12:45:00-03', '360436', '93630', 'Group 10', 'ogol:12927097'),  -- Meia Noite x Coimbra-MG
    (2, timestamptz '2027-01-06 15:00:00-03', '58446', '38723', 'Group 10', 'ogol:12927098'),  -- CSE x Cuiabá
    (3, timestamptz '2027-01-09 12:45:00-03', '93630', '58446', 'Group 10', 'ogol:12927099'),  -- Coimbra-MG x CSE
    (3, timestamptz '2027-01-09 15:00:00-03', '360436', '38723', 'Group 10', 'ogol:12927100'),  -- Meia Noite x Cuiabá
    (1, timestamptz '2027-01-04 18:45:00-03', '34109', '84959', 'Group 11', 'ogol:12927101'),  -- XV de Jaú x Ji-Paraná
    (1, timestamptz '2027-01-04 21:00:00-03', '31184', '60195', 'Group 11', 'ogol:12927102'),  -- Bahia x Grêmio Novorizontino
    (2, timestamptz '2027-01-07 16:45:00-03', '84959', '31184', 'Group 11', 'ogol:12927103'),  -- Ji-Paraná x Bahia
    (2, timestamptz '2027-01-07 19:00:00-03', '34109', '60195', 'Group 11', 'ogol:12927104'),  -- XV de Jaú x Grêmio Novorizontino
    (3, timestamptz '2027-01-10 15:00:00-03', '60195', '84959', 'Group 11', 'ogol:12927105'),  -- Grêmio Novorizontino x Ji-Paraná
    (3, timestamptz '2027-01-10 17:15:00-03', '34109', '31184', 'Group 11', 'ogol:12927106'),  -- XV de Jaú x Bahia
    (1, timestamptz '2027-01-03 12:45:00-03', '271108', '262339', 'Group 12', 'ogol:12927107'),  -- Comercial Tietê x Macapá
    (1, timestamptz '2027-01-03 15:00:00-03', '31187', '43683', 'Group 12', 'ogol:12927108'),  -- Náutico x Ituano
    (2, timestamptz '2027-01-06 12:45:00-03', '271108', '43683', 'Group 12', 'ogol:12927109'),  -- Comercial Tietê x Ituano
    (2, timestamptz '2027-01-06 15:00:00-03', '262339', '31187', 'Group 12', 'ogol:12927110'),  -- Macapá x Náutico
    (3, timestamptz '2027-01-09 12:45:00-03', '43683', '262339', 'Group 12', 'ogol:12927111'),  -- Ituano x Macapá
    (3, timestamptz '2027-01-09 15:00:00-03', '271108', '31187', 'Group 12', 'ogol:12927112'),  -- Comercial Tietê x Náutico
    (1, timestamptz '2027-01-03 18:45:00-03', '43169', '326826', 'Group 13', 'ogol:12927113'),  -- Comercial x QFC
    (1, timestamptz '2027-01-03 21:00:00-03', '27004', '36275', 'Group 13', 'ogol:12927114'),  -- Botafogo x Capivariano
    (2, timestamptz '2027-01-06 16:45:00-03', '43169', '36275', 'Group 13', 'ogol:12927115'),  -- Comercial x Capivariano
    (2, timestamptz '2027-01-06 19:00:00-03', '326826', '27004', 'Group 13', 'ogol:12927116'),  -- QFC x Botafogo
    (3, timestamptz '2027-01-09 10:00:00-03', '43169', '27004', 'Group 13', 'ogol:12927117'),  -- Comercial x Botafogo
    (3, timestamptz '2027-01-09 12:45:00-03', '36275', '326826', 'Group 13', 'ogol:12927118'),  -- Capivariano x QFC
    (1, timestamptz '2027-01-03 16:45:00-03', '31824', '34261', 'Group 14', 'ogol:12927119'),  -- Coritiba x Botafogo-SP
    (1, timestamptz '2027-01-03 19:00:00-03', '332285', '248816', 'Group 14', 'ogol:12927120'),  -- I9 FC x União-MS
    (2, timestamptz '2027-01-06 18:45:00-03', '332285', '34261', 'Group 14', 'ogol:12927121'),  -- I9 FC x Botafogo-SP
    (2, timestamptz '2027-01-06 21:00:00-03', '248816', '31824', 'Group 14', 'ogol:12927122'),  -- União-MS x Coritiba
    (3, timestamptz '2027-01-09 16:45:00-03', '34261', '248816', 'Group 14', 'ogol:12927123'),  -- Botafogo-SP x União-MS
    (3, timestamptz '2027-01-09 19:00:00-03', '332285', '31824', 'Group 14', 'ogol:12927124'),  -- I9 FC x Coritiba
    (1, timestamptz '2027-01-04 16:45:00-03', '233757', '244653', 'Group 15', 'ogol:12927125'),  -- Grêmio São-Carlense x Capitão Poço
    (1, timestamptz '2027-01-04 19:00:00-03', '26824', '349320', 'Group 15', 'ogol:12927126'),  -- São Paulo x Quixadá
    (2, timestamptz '2027-01-07 17:00:00-03', '244653', '26824', 'Group 15', 'ogol:12927127'),  -- Capitão Poço x São Paulo
    (2, timestamptz '2027-01-07 19:15:00-03', '233757', '349320', 'Group 15', 'ogol:12927128'),  -- Grêmio São-Carlense x Quixadá
    (3, timestamptz '2027-01-10 08:45:00-03', '349320', '244653', 'Group 15', 'ogol:12927129'),  -- Quixadá x Capitão Poço
    (3, timestamptz '2027-01-10 11:00:00-03', '233757', '26824', 'Group 15', 'ogol:12927130'),  -- Grêmio São-Carlense x São Paulo
    (1, timestamptz '2027-01-03 12:45:00-03', '332103', '38488', 'Group 16', 'ogol:12927131'),  -- Paulinense x São José-RS
    (1, timestamptz '2027-01-03 15:00:00-03', '36428', '59709', 'Group 16', 'ogol:12927132'),  -- Avaí x Noroeste
    (2, timestamptz '2027-01-06 12:45:00-03', '332103', '59709', 'Group 16', 'ogol:12927133'),  -- Paulinense x Noroeste
    (2, timestamptz '2027-01-06 15:00:00-03', '38488', '36428', 'Group 16', 'ogol:12927134'),  -- São José-RS x Avaí
    (3, timestamptz '2027-01-09 12:45:00-03', '59709', '38488', 'Group 16', 'ogol:12927135'),  -- Noroeste x São José-RS
    (3, timestamptz '2027-01-09 15:00:00-03', '332103', '36428', 'Group 16', 'ogol:12927136'),  -- Paulinense x Avaí
    (1, timestamptz '2027-01-04 12:45:00-03', '299459', '27265', 'Group 17', 'ogol:12927137'),  -- Cosmopolitano x Madureira
    (1, timestamptz '2027-01-04 15:00:00-03', '78683', '83768', 'Group 17', 'ogol:12927138'),  -- Remo x EC Água Santa
    (2, timestamptz '2027-01-07 12:45:00-03', '299459', '83768', 'Group 17', 'ogol:12927139'),  -- Cosmopolitano x EC Água Santa
    (2, timestamptz '2027-01-07 15:00:00-03', '27265', '78683', 'Group 17', 'ogol:12927140'),  -- Madureira x Remo
    (3, timestamptz '2027-01-10 08:45:00-03', '83768', '27265', 'Group 17', 'ogol:12927141'),  -- EC Água Santa x Madureira
    (3, timestamptz '2027-01-10 11:00:00-03', '299459', '78683', 'Group 17', 'ogol:12927142'),  -- Cosmopolitano x Remo
    (1, timestamptz '2027-01-03 19:00:00-03', '31186', '60118', 'Group 18', 'ogol:12927143'),  -- Santos x Itabaiana
    (1, timestamptz '2027-01-03 21:15:00-03', '55042', '264032', 'Group 18', 'ogol:12927144'),  -- União São João x Porto Vitória
    (2, timestamptz '2027-01-06 15:15:00-03', '55042', '60118', 'Group 18', 'ogol:12927145'),  -- União São João x Itabaiana
    (2, timestamptz '2027-01-06 17:30:00-03', '264032', '31186', 'Group 18', 'ogol:12927146'),  -- Porto Vitória x Santos
    (3, timestamptz '2027-01-09 16:45:00-03', '60118', '264032', 'Group 18', 'ogol:12927147'),  -- Itabaiana x Porto Vitória
    (3, timestamptz '2027-01-09 19:00:00-03', '55042', '31186', 'Group 18', 'ogol:12927148'),  -- União São João x Santos
    (1, timestamptz '2027-01-04 12:45:00-03', '34272', '324161', 'Group 19', 'ogol:12927149'),  -- Flamengo-SP x Campo Grande-MS
    (1, timestamptz '2027-01-04 15:00:00-03', '50944', '34262', 'Group 19', 'ogol:12927150'),  -- Ceará x XV de Piracicaba
    (2, timestamptz '2027-01-07 12:45:00-03', '324161', '50944', 'Group 19', 'ogol:12927151'),  -- Campo Grande-MS x Ceará
    (2, timestamptz '2027-01-07 15:00:00-03', '34272', '34262', 'Group 19', 'ogol:12927152'),  -- Flamengo-SP x XV de Piracicaba
    (3, timestamptz '2027-01-10 12:45:00-03', '34262', '324161', 'Group 19', 'ogol:12927153'),  -- XV de Piracicaba x Campo Grande-MS
    (3, timestamptz '2027-01-10 15:00:00-03', '34272', '50944', 'Group 19', 'ogol:12927154'),  -- Flamengo-SP x Ceará
    (1, timestamptz '2027-01-04 16:45:00-03', '388050', '331655', 'Group 20', 'ogol:12927155'),  -- Terceiro Milênio x EC Tailândia
    (1, timestamptz '2027-01-04 19:00:00-03', '243009', '34267', 'Group 20', 'ogol:12927156'),  -- Retrô FC x Portuguesa
    (2, timestamptz '2027-01-07 16:45:00-03', '388050', '34267', 'Group 20', 'ogol:12927157'),  -- Terceiro Milênio x Portuguesa
    (2, timestamptz '2027-01-07 19:00:00-03', '331655', '243009', 'Group 20', 'ogol:12927158'),  -- EC Tailândia x Retrô FC
    (3, timestamptz '2027-01-10 08:45:00-03', '34267', '331655', 'Group 20', 'ogol:12927159'),  -- Portuguesa x EC Tailândia
    (3, timestamptz '2027-01-10 11:00:00-03', '388050', '243009', 'Group 20', 'ogol:12927160'),  -- Terceiro Milênio x Retrô FC
    (1, timestamptz '2027-01-03 08:45:00-03', '34283', '92993', 'Group 21', 'ogol:12927161'),  -- União Mogi x Barra-SC
    (1, timestamptz '2027-01-03 11:00:00-03', '27266', '261265', 'Group 21', 'ogol:12927162'),  -- Vasco x Camaçariense
    (2, timestamptz '2027-01-06 12:45:00-03', '34283', '261265', 'Group 21', 'ogol:12927163'),  -- União Mogi x Camaçariense
    (2, timestamptz '2027-01-06 15:00:00-03', '92993', '27266', 'Group 21', 'ogol:12927164'),  -- Barra-SC x Vasco
    (3, timestamptz '2027-01-09 10:30:00-03', '34283', '27266', 'Group 21', 'ogol:12927165'),  -- União Mogi x Vasco
    (3, timestamptz '2027-01-09 12:45:00-03', '261265', '92993', 'Group 21', 'ogol:12927166'),  -- Camaçariense x Barra-SC
    (1, timestamptz '2027-01-04 12:45:00-03', '347087', '270993', 'Group 22', 'ogol:12927169'),  -- Itaquaquecetuba Athletico x Sobradinho
    (1, timestamptz '2027-01-04 15:00:00-03', '26870', '34108', 'Group 22', 'ogol:12927170'),  -- América Mineiro x Ferroviária
    (2, timestamptz '2027-01-07 12:45:00-03', '270993', '26870', 'Group 22', 'ogol:12927171'),  -- Sobradinho x América Mineiro
    (2, timestamptz '2027-01-07 15:00:00-03', '347087', '34108', 'Group 22', 'ogol:12927172'),  -- Itaquaquecetuba Athletico x Ferroviária
    (3, timestamptz '2027-01-10 08:45:00-03', '34108', '270993', 'Group 22', 'ogol:12927173'),  -- Ferroviária x Sobradinho
    (3, timestamptz '2027-01-10 11:00:00-03', '347087', '26870', 'Group 22', 'ogol:12927174'),  -- Itaquaquecetuba Athletico x América Mineiro
    (1, timestamptz '2027-01-04 17:15:00-03', '26825', '103157', 'Group 23', 'ogol:12927175'),  -- Internacional x Independência-AC
    (1, timestamptz '2027-01-04 19:30:00-03', '36291', '100028', 'Group 23', 'ogol:12927176'),  -- Taubaté x GAS
    (2, timestamptz '2027-01-07 18:45:00-03', '36291', '103157', 'Group 23', 'ogol:12927177'),  -- Taubaté x Independência-AC
    (2, timestamptz '2027-01-07 21:00:00-03', '100028', '26825', 'Group 23', 'ogol:12927178'),  -- GAS x Internacional
    (3, timestamptz '2027-01-10 16:45:00-03', '103157', '100028', 'Group 23', 'ogol:12927179'),  -- Independência-AC x GAS
    (3, timestamptz '2027-01-10 19:00:00-03', '36291', '26825', 'Group 23', 'ogol:12927180'),  -- Taubaté x Internacional
    (1, timestamptz '2027-01-04 12:45:00-03', '278995', '327020', 'Group 24', 'ogol:12927181'),  -- Atlético Guaratinguetá x Rio Grande SAF
    (1, timestamptz '2027-01-04 15:00:00-03', '27009', '34263', 'Group 24', 'ogol:12927182'),  -- Vila Nova x São José
    (2, timestamptz '2027-01-07 12:45:00-03', '327020', '27009', 'Group 24', 'ogol:12927183'),  -- Rio Grande SAF x Vila Nova
    (2, timestamptz '2027-01-07 15:00:00-03', '278995', '34263', 'Group 24', 'ogol:12927184'),  -- Atlético Guaratinguetá x São José
    (3, timestamptz '2027-01-10 08:45:00-03', '34263', '327020', 'Group 24', 'ogol:12927185'),  -- São José x Rio Grande SAF
    (3, timestamptz '2027-01-10 11:00:00-03', '278995', '27009', 'Group 24', 'ogol:12927186'),  -- Atlético Guaratinguetá x Vila Nova
    (1, timestamptz '2027-01-05 18:45:00-03', '59978', '271668', 'Group 25', 'ogol:12927187'),  -- Santa Cruz x FC Cascavel
    (1, timestamptz '2027-01-05 21:00:00-03', '31182', '115453', 'Group 25', 'ogol:12927188'),  -- Palmeiras x Pinheiro-MA
    (2, timestamptz '2027-01-08 18:45:00-03', '115453', '59978', 'Group 25', 'ogol:12927189'),  -- Pinheiro-MA x Santa Cruz
    (2, timestamptz '2027-01-08 21:00:00-03', '31182', '271668', 'Group 25', 'ogol:12927190'),  -- Palmeiras x FC Cascavel
    (3, timestamptz '2027-01-11 16:45:00-03', '271668', '115453', 'Group 25', 'ogol:12927191'),  -- FC Cascavel x Pinheiro-MA
    (3, timestamptz '2027-01-11 19:00:00-03', '31182', '59978', 'Group 25', 'ogol:12927192'),  -- Palmeiras x Santa Cruz
    (1, timestamptz '2027-01-04 16:45:00-03', '27035', '58451', 'Group 26', 'ogol:12927193'),  -- Juventude x Fluminense de Feira
    (1, timestamptz '2027-01-04 19:00:00-03', '299295', '58427', 'Group 26', 'ogol:12927194'),  -- Sfera FC x São Paulo-AP
    (2, timestamptz '2027-01-07 16:45:00-03', '58427', '27035', 'Group 26', 'ogol:12927195'),  -- São Paulo-AP x Juventude
    (2, timestamptz '2027-01-07 19:00:00-03', '299295', '58451', 'Group 26', 'ogol:12927196'),  -- Sfera FC x Fluminense de Feira
    (3, timestamptz '2027-01-10 15:00:00-03', '58451', '58427', 'Group 26', 'ogol:12927197'),  -- Fluminense de Feira x São Paulo-AP
    (3, timestamptz '2027-01-10 17:15:00-03', '299295', '27035', 'Group 26', 'ogol:12927198'),  -- Sfera FC x Juventude
    (1, timestamptz '2027-01-04 18:45:00-03', '34289', '297529', 'Group 27', 'ogol:12927199'),  -- Osasco Sporting x Batalhão
    (1, timestamptz '2027-01-04 21:00:00-03', '27025', '102412', 'Group 27', 'ogol:12927200'),  -- Fluminense x Fast Clube
    (2, timestamptz '2027-01-07 19:00:00-03', '297529', '27025', 'Group 27', 'ogol:12927201'),  -- Batalhão x Fluminense
    (2, timestamptz '2027-01-07 21:15:00-03', '34289', '102412', 'Group 27', 'ogol:12927202'),  -- Osasco Sporting x Fast Clube
    (3, timestamptz '2027-01-10 08:45:00-03', '102412', '297529', 'Group 27', 'ogol:12927203'),  -- Fast Clube x Batalhão
    (3, timestamptz '2027-01-10 11:00:00-03', '34289', '27025', 'Group 27', 'ogol:12927204'),  -- Osasco Sporting x Fluminense
    (1, timestamptz '2027-01-04 16:45:00-03', '345872', '59499', 'Group 28', 'ogol:12927205'),  -- Centro Olímpico x Sampaio Corrêa-RJ
    (1, timestamptz '2027-01-04 19:00:00-03', '38725', '34274', 'Group 28', 'ogol:12927206'),  -- CRB x Portuguesa Santista
    (2, timestamptz '2027-01-07 18:45:00-03', '59499', '38725', 'Group 28', 'ogol:12927207'),  -- Sampaio Corrêa-RJ x CRB
    (2, timestamptz '2027-01-07 21:00:00-03', '345872', '34274', 'Group 28', 'ogol:12927208'),  -- Centro Olímpico x Portuguesa Santista
    (3, timestamptz '2027-01-10 15:00:00-03', '34274', '59499', 'Group 28', 'ogol:12927209'),  -- Portuguesa Santista x Sampaio Corrêa-RJ
    (3, timestamptz '2027-01-10 17:15:00-03', '345872', '38725', 'Group 28', 'ogol:12927210'),  -- Centro Olímpico x CRB
    (1, timestamptz '2027-01-04 08:45:00-03', '34277', '271671', 'Group 29', 'ogol:12927211'),  -- Nacional-SP x Patriotas-PR
    (1, timestamptz '2027-01-04 11:00:00-03', '38477', '34268', 'Group 29', 'ogol:12927212'),  -- Sport x São Bernardo
    (2, timestamptz '2027-01-07 12:45:00-03', '34277', '34268', 'Group 29', 'ogol:12927213'),  -- Nacional-SP x São Bernardo
    (2, timestamptz '2027-01-07 15:00:00-03', '271671', '38477', 'Group 29', 'ogol:12927214'),  -- Patriotas-PR x Sport
    (3, timestamptz '2027-01-10 12:45:00-03', '34268', '271671', 'Group 29', 'ogol:12927215'),  -- São Bernardo x Patriotas-PR
    (3, timestamptz '2027-01-10 15:00:00-03', '34277', '38477', 'Group 29', 'ogol:12927216'),  -- Nacional-SP x Sport
    (1, timestamptz '2027-01-03 12:45:00-03', '34264', '237395', 'Group 30', 'ogol:12927217'),  -- Juventus-SP x Canaã
    (1, timestamptz '2027-01-03 15:00:00-03', '31189', '34452', 'Group 30', 'ogol:12927218'),  -- Criciúma x EC São Bernardo
    (2, timestamptz '2027-01-06 08:45:00-03', '237395', '31189', 'Group 30', 'ogol:12927219'),  -- Canaã x Criciúma
    (2, timestamptz '2027-01-06 11:00:00-03', '34264', '34452', 'Group 30', 'ogol:12927220'),  -- Juventus-SP x EC São Bernardo
    (3, timestamptz '2027-01-09 12:45:00-03', '34452', '237395', 'Group 30', 'ogol:12927221'),  -- EC São Bernardo x Canaã
    (3, timestamptz '2027-01-09 15:00:00-03', '34264', '31189', 'Group 30', 'ogol:12927222'),  -- Juventus-SP x Criciúma
    (1, timestamptz '2027-01-05 15:00:00-03', '27021', '295737', 'Group 31', 'ogol:12927223'),  -- Cruzeiro x Treze
    (1, timestamptz '2027-01-05 17:15:00-03', '34270', '322216', 'Group 31', 'ogol:12927224'),  -- Santo André x Amadense
    (2, timestamptz '2027-01-08 16:45:00-03', '34270', '295737', 'Group 31', 'ogol:12927225'),  -- Santo André x Treze
    (2, timestamptz '2027-01-08 19:00:00-03', '322216', '27021', 'Group 31', 'ogol:12927226'),  -- Amadense x Cruzeiro
    (3, timestamptz '2027-01-11 18:45:00-03', '295737', '322216', 'Group 31', 'ogol:12927227'),  -- Treze x Amadense
    (3, timestamptz '2027-01-11 21:00:00-03', '34270', '27021', 'Group 31', 'ogol:12927228'),  -- Santo André x Cruzeiro
    (1, timestamptz '2027-01-04 10:00:00-03', '262229', '50935', 'Group 32', 'ogol:12927229'),  -- Ibrachina FC x Paysandu
    (1, timestamptz '2027-01-04 13:15:00-03', '41599', '38634', 'Group 32', 'ogol:12927230'),  -- Atlético Goianiense x Brasiliense
    (2, timestamptz '2027-01-07 10:00:00-03', '50935', '41599', 'Group 32', 'ogol:12927231'),  -- Paysandu x Atlético Goianiense
    (2, timestamptz '2027-01-07 13:15:00-03', '262229', '38634', 'Group 32', 'ogol:12927232'),  -- Ibrachina FC x Brasiliense
    (3, timestamptz '2027-01-10 08:45:00-03', '38634', '50935', 'Group 32', 'ogol:12927233'),  -- Brasiliense x Paysandu
    (3, timestamptz '2027-01-10 11:00:00-03', '262229', '41599', 'Group 32', 'ogol:12927234')  -- Ibrachina FC x Atlético Goianiense
) as v(rodada, data, casa, fora, grupo, link)
join og_time fc on fc.og = v.casa
join og_time fv on fv.og = v.fora
cross join (select id from competicoes where nome = 'Copinha') c
where not exists (select 1 from jogos j where j.linkdetalhes = v.link);

-- Conferência
select c.id as competicao, c.nome,
       (select count(*) from competicaofases f where f.competicaoid = c.id) as fases,
       (select count(*) from jogos j where j.competicaoid = c.id) as jogos,
       (select count(distinct x.t) from jogos j cross join lateral (values (j.timecasaid), (j.timevisitanteid)) x(t)
         where j.competicaoid = c.id) as times
from competicoes c where c.nome = 'Copinha';

commit;
