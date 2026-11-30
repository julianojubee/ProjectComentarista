-- Copa do Brasil Feminina 2026, importada do Flashscore.
-- Nem a api-football nem o FotMob cobrem o torneio; a fonte é o Flashscore
-- (de-para em ControleFutebolWeb/wwwroot/data/flashscore-copa-do-brasil-feminina.json).
-- O "Reimportar dados" de cada jogo busca placar, lances e estatísticas lá
-- (FlashscoreService), pelo LinkDetalhes 'flashscore:<id>'.
--
-- O que o script faz, sem depender dos ids do banco:
--   1. cria os 47 times que não existem (nome "<time> W", escudo do Flashscore, IdApi 0);
--   2. cria a competição "Copa do Brasil Feminina" (MATA_MATA, como a Copa do Brasil masculina);
--   3. cria os 72 jogos, com Grupo no padrão de rounds da api-football.
-- Os 19 times que já existiam são achados pelo idapi da api-football (o mesmo em dev e
-- produção) e o Taubaté W pelo nome. Idempotente; aborta se algum time não for achado.
--
-- Rodar no servidor:
--   sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f copa-do-brasil-feminina-2026-flashscore.sql

begin;

-- Formação padrão (4-3-3), pelo nome: o id muda entre os bancos.
create temp table fs_formacao on commit drop as
select coalesce((select id from formacoes where nome = '4-3-3' order by id limit 1),
                (select min(id) from formacoes)) as id;

-- 1. Times novos
insert into times (nome, cidade, escudourl, idapi, corprincipal, corsecundaria, formacaopadraoid, ehselecao, heroimagemopacidade, heroimagemposicaoy)
select v.nome, 'Importado', v.escudo, 0, '#000000', '#FFFFFF', (select id from fs_formacao), false, 35, 50
from (values
    ('3B da Amazônia W', 'https://static.flashscore.com/res/image/data/IDooQHne-ADRXyo34.png'),
    ('Araguari W', 'https://static.flashscore.com/res/image/data/2yAgpqRq-Y1o1VMDr.png'),
    ('Atlético-PI W', 'https://static.flashscore.com/res/image/data/6q932xB6-pvh4tn1h.png'),
    ('Atlético de Alagoinhas W', 'https://static.flashscore.com/res/image/data/SGENssU0-KxCGHEyq.png'),
    ('Ação W', 'https://static.flashscore.com/res/image/data/GY6xevDN-hQM3AJWF.png'),
    ('Brasil de Farroupilha W', 'https://static.flashscore.com/res/image/data/2B6y2wWH-8O5GXxzT.png'),
    ('Ceará W', 'https://static.flashscore.com/res/image/data/r1zOHxCN-lYgteHb1.png'),
    ('Coritiba W', 'https://static.flashscore.com/res/image/data/voXevmjC-jycsxXHH.png'),
    ('Cresspom W', 'https://static.flashscore.com/res/image/data/beTKslS0-t2sfW1Fn.png'),
    ('Criciúma W', 'https://static.flashscore.com/res/image/data/MJNZGxXH-0tyg52jq.png'),
    ('Doce Mel W', 'https://static.flashscore.com/res/image/data/8SVrJCT0-h4uBWHMq.png'),
    ('Galvez W', 'https://static.flashscore.com/res/image/data/tnqLabUH-Q5548yj2.png'),
    ('Guarani de Paripueira W', 'https://static.flashscore.com/res/image/data/EDzHJoS0-SdhAfKZK.png'),
    ('Heips W', 'https://static.flashscore.com/res/image/data/nkRBPYU0-dW43MMf0.png'),
    ('Ipojuca W', 'https://static.flashscore.com/res/image/data/hx7ZjNVH-8MxhQWC9.png'),
    ('Itabirito W', 'https://static.flashscore.com/res/image/data/MJLoamUH-YJMM9EqO.png'),
    ('Itacoatiara W', 'https://static.flashscore.com/res/image/data/jB1DBsVH-UT4nbhzT.png'),
    ('Itapuense W', 'https://static.flashscore.com/res/image/data/zNe0yvRq-8CefGvtc.png'),
    ('Juventude-SE W', 'https://static.flashscore.com/res/image/data/E7FH43ne-GQnGMutT.png'),
    ('Mauaense W', 'https://static.flashscore.com/res/image/data/4OOcGBSq-4dzgYks5.png'),
    ('Minas Brasília W', 'https://static.flashscore.com/res/image/data/OUp6blSq-tOKiILcL.png'),
    ('Mixto-PB W', 'https://static.flashscore.com/res/image/data/QZpVNXPq-M35ASqDd.png'),
    ('Pantanal W', 'https://static.flashscore.com/res/image/data/GC3I8W7k-zuqRUK7g.png'),
    ('Paraíso EC W', 'https://static.flashscore.com/res/image/data/IwRyQzWH-hSuFdiqL.png'),
    ('Paysandu W', 'https://static.flashscore.com/res/image/data/C84CrCS0-Y5kDzKyD.png'),
    ('Peñarol W', 'https://static.flashscore.com/res/image/data/x07vxxkC-lbJffiK3.png'),
    ('Planalto EC W', 'https://static.flashscore.com/res/image/data/CYwuhojC-ramnmw4I.png'),
    ('Portuguesa-AP W', 'https://static.flashscore.com/res/image/data/GbbiUYA6-zLIABeIh.png'),
    ('Prosperidade W', 'https://static.flashscore.com/res/image/data/pbIOcX76-Wp7nTQzb.png'),
    ('Pérolas Negras W', 'https://static.flashscore.com/res/image/data/pdyx2pne-zHSEOBm7.png'),
    ('R4 EC W', 'https://static.flashscore.com/res/image/data/hCDEJ8me-AN6St7zi.png'),
    ('Realidade Jovem W', 'https://static.flashscore.com/res/image/data/vaxNIpme-GMILde9F.png'),
    ('Remo W', 'https://static.flashscore.com/res/image/data/O0LDLK7k-jmR9w1Dk.png'),
    ('Rio Negro-RR W', 'https://static.flashscore.com/res/image/data/bXOxN9Pq-WGDDwtwp.png'),
    ('Rolim de Moura W', 'https://static.flashscore.com/res/image/data/UJRUjx7k-MTzYSlIL.png'),
    ('Sampaio Corrêa W', 'https://static.flashscore.com/res/image/data/x0emgxT0-2FU0UWT5.png'),
    ('São João-PI W', 'https://static.flashscore.com/res/image/data/YkBeEnUH-CMNTeASt.png'),
    ('Sport W', 'https://static.flashscore.com/res/image/data/WrU0J0Qq-fezSJdFa.png'),
    ('São José W', 'https://static.flashscore.com/res/image/data/I1Z49uWH-8pNUUU3p.png'),
    ('São Raimundo-RR W', 'https://static.flashscore.com/res/image/data/EJcuwglC-Mg25TCM5.png'),
    ('Tiradentes-PA W', 'https://static.flashscore.com/res/image/data/WdHv9TVH-z7yTZ5j4.png'),
    ('UD Alagoana W', 'https://static.flashscore.com/res/image/data/v9NHMWme-4zPj6Fqf.png'),
    ('União-RN W', 'https://static.flashscore.com/res/image/data/UNm2nL7k-lprq1NR8.png'),
    ('Vasco W', 'https://static.flashscore.com/res/image/data/napucQS0-bam8o1Nj.png'),
    ('Vila Nova W', 'https://static.flashscore.com/res/image/data/Wb04mWRq-2cBpvpI9.png'),
    ('Várzea Grande W', 'https://static.flashscore.com/res/image/data/tI3uyiUH-xxeLzieF.png'),
    ('Ypiranga-AP W', 'https://static.flashscore.com/res/image/data/QH96ELA6-IBSy4Frn.png')
) as v(nome, escudo)
where not exists (select 1 from times t where t.nome = v.nome);

-- De-para id do Flashscore -> times.id (por idapi; os sem idapi, por nome)
create temp table fs_time on commit drop as
select m.fs, (select t.id from times t
              where (m.idapi is not null and t.idapi = m.idapi)
                 or (m.nome is not null and t.nome = m.nome)
              order by t.id limit 1) as timeid
from (values
    ('8Aa1uTgO', null, '3B da Amazônia W'),
    ('4xVVf8gB', 1802, null),
    ('0YkLBRcL', null, 'Araguari W'),
    ('l6WLSjW7', null, 'Atlético-PI W'),
    ('fcCAhlyI', null, 'Atlético de Alagoinhas W'),
    ('tzr2c1F9', 18727, null),
    ('v9t6hy8A', null, 'Ação W'),
    ('tbHEpGs4', 16496, null),
    ('8InmcPIF', 16497, null),
    ('lhPk8MMq', 18728, null),
    ('Asabt76G', null, 'Brasil de Farroupilha W'),
    ('vi2HGHD9', null, 'Ceará W'),
    ('GM2EGpIu', 1798, null),
    ('UivlpDFj', null, 'Coritiba W'),
    ('z5Ut3KCL', null, 'Cresspom W'),
    ('n5wgMug6', null, 'Criciúma W'),
    ('riL9CeMs', 9980, null),
    ('MsFyKsuH', null, 'Doce Mel W'),
    ('ObnQqNUk', 1795, null),
    ('b18FMqgM', 1794, null),
    ('2kWAeupM', 23157, null),
    ('0OEs4erg', null, 'Galvez W'),
    ('MmwIIKP9', 1817, null),
    ('xCfpSzno', null, 'Guarani de Paripueira W'),
    ('80YOwe3s', null, 'Heips W'),
    ('fHiUlG3I', 3826, null),
    ('2JfV3Tkp', null, 'Ipojuca W'),
    ('xpEQROic', null, 'Itabirito W'),
    ('hMwKDraM', null, 'Itacoatiara W'),
    ('AqPIfP5S', null, 'Itapuense W'),
    ('riGXKNPA', 25825, null),
    ('j5gH3FnQ', null, 'Juventude-SE W'),
    ('rTenNqt2', null, 'Mauaense W'),
    ('UFHCxt63', null, 'Minas Brasília W'),
    ('nsHwaO27', 27652, null),
    ('jJ0JIXLF', null, 'Mixto-PB W'),
    ('GKpN8J07', 9981, null),
    ('x2qxbtCE', null, 'Pantanal W'),
    ('dfpBF4U9', null, 'Paraíso EC W'),
    ('8bRFbCUq', null, 'Paysandu W'),
    ('rFpUSBAt', null, 'Peñarol W'),
    ('06ZEi6WG', null, 'Planalto EC W'),
    ('YTxodKtR', null, 'Portuguesa-AP W'),
    ('KUOGKU9d', null, 'Prosperidade W'),
    ('dMIctOar', null, 'Pérolas Negras W'),
    ('IT86LZyc', null, 'R4 EC W'),
    ('b9mIkZiT', null, 'Realidade Jovem W'),
    ('U7IqIL9T', null, 'Remo W'),
    ('xGzp4Y6M', null, 'Rio Negro-RR W'),
    ('zJ6qGyGG', null, 'Rolim de Moura W'),
    ('rLxJCnun', null, 'Sampaio Corrêa W'),
    ('MJMWMFRI', 1811, null),
    ('tzp5WYWr', null, 'São João-PI W'),
    ('p2CDqdza', null, 'Sport W'),
    ('ABzlxx6b', null, 'São José W'),
    ('QNUAmMz8', 9982, null),
    ('I3o7GpF3', null, 'São Raimundo-RR W'),
    ('Q9LkDTIK', null, 'Taubaté W'),
    ('zVtIDxVq', null, 'Tiradentes-PA W'),
    ('KlTJcA9h', null, 'UD Alagoana W'),
    ('vqcFJD69', null, 'União-RN W'),
    ('htf1ZG8n', null, 'Vasco W'),
    ('hzkwStSR', null, 'Vila Nova W'),
    ('jPI8wMjc', 3828, null),
    ('88UfaNpc', null, 'Várzea Grande W'),
    ('lKmgewOi', null, 'Ypiranga-AP W')
) as m(fs, idapi, nome);

do $$
declare faltando text;
begin
    select string_agg(fs, ', ') into faltando from fs_time where timeid is null;
    if faltando is not null then
        raise exception 'Time(s) do Flashscore sem correspondente na base: %', faltando;
    end if;
end $$;

-- 2. Competição
insert into competicoes (nome, regiao, tipo, ehselecaonacional, toptier, logourl)
select 'Copa do Brasil Feminina', 'Brasil', 'MATA_MATA', false, false,
       'https://static.flashscore.com/res/image/data/8EUmAOiD-jeLYprK6.png'
where not exists (select 1 from competicoes where nome = 'Copa do Brasil Feminina');

-- 3. Jogos
-- Jogo encerrado sem placar é W.O.: fica Finalizado, sem placar (inventar 3×0 entraria
-- nas estatísticas como gol), e a observação diz quem avançou.
insert into jogos (rodada, data, timecasaid, placarcasa, timevisitanteid, placarvisitante, grupo, status, linkdetalhes,
                   observacoes, competicaoid, temporada, formacaocasaid, formacaovisitanteid, partidaapiid, eventkey,
                   atualizado, analisado)
select 0, v.data, fc.timeid, v.pc::int, fv.timeid, v.pv::int, v.grupo, v.status, v.link,
       v.obs, c.id, 2026, (select id from fs_formacao), (select id from fs_formacao), 0, 0, 0, 0
from (values
    ('1/128-finals', to_timestamp(1776898800), 'x2qxbtCE', 1, 'tzp5WYWr', 2, 'Finalizado', 'flashscore:W6tUWKh3', null),
    ('1/128-finals', to_timestamp(1776969000), 'rLxJCnun', 3, 'YTxodKtR', 2, 'Finalizado', 'flashscore:AHspTxhS', null),
    ('Round of 128', to_timestamp(1777399200), '0YkLBRcL', 5, 'AqPIfP5S', 2, 'Finalizado', 'flashscore:Q7U2YXT7', null),
    ('Round of 128', to_timestamp(1777413600), '0OEs4erg', 1, 'vqcFJD69', 5, 'Finalizado', 'flashscore:joMldyME', null),
    ('Round of 128', to_timestamp(1777485600), 'UivlpDFj', 1, 'jJ0JIXLF', 0, 'Finalizado', 'flashscore:x4qxVbNF', null),
    ('Round of 128', to_timestamp(1777485600), 'z5Ut3KCL', 0, 'j5gH3FnQ', 1, 'Finalizado', 'flashscore:xOkxzo5C', null),
    ('Round of 128', to_timestamp(1777485600), 'n5wgMug6', 1, 'IT86LZyc', 0, 'Finalizado', 'flashscore:IsRfzfae', null),
    ('Round of 128', to_timestamp(1777485600), 'xCfpSzno', 3, 'ABzlxx6b', 4, 'Finalizado', 'flashscore:EoxHsx7L', null),
    ('Round of 128', to_timestamp(1777485600), '2JfV3Tkp', 2, 'U7IqIL9T', 1, 'Finalizado', 'flashscore:lQyOLfp2', null),
    ('Round of 128', to_timestamp(1777485600), 'b9mIkZiT', 1, 'xpEQROic', 2, 'Finalizado', 'flashscore:t0YFNGFk', null),
    ('Round of 128', to_timestamp(1777485600), 'rLxJCnun', 2, '88UfaNpc', 1, 'Finalizado', 'flashscore:GbEuUF87', null),
    ('Round of 128', to_timestamp(1777485600), 'zVtIDxVq', 2, '06ZEi6WG', 4, 'Finalizado', 'flashscore:tKO9qbx9', null),
    ('Round of 128', to_timestamp(1777489200), 'rFpUSBAt', null, 'fcCAhlyI', null, 'Finalizado', 'flashscore:AylpYOZO', 'W.O. — vitória de Peñarol F (Flashscore)'),
    ('Round of 128', to_timestamp(1777489200), 'I3o7GpF3', 0, '80YOwe3s', 1, 'Finalizado', 'flashscore:pUSnxGUr', null),
    ('Round of 128', to_timestamp(1777491000), 'zJ6qGyGG', 1, 'rTenNqt2', 2, 'Finalizado', 'flashscore:MXrMwT5m', null),
    ('Round of 128', to_timestamp(1777496400), 'dfpBF4U9', 1, 'lKmgewOi', 2, 'Finalizado', 'flashscore:40lr9H0d', null),
    ('Round of 128', to_timestamp(1777500000), 'KUOGKU9d', 1, 'Asabt76G', 0, 'Finalizado', 'flashscore:UcnUy7z0', null),
    ('Round of 128', to_timestamp(1778176800), 'dMIctOar', 1, 'tzp5WYWr', 2, 'Finalizado', 'flashscore:6LfVjveo', null),
    ('Round of 64', to_timestamp(1778621400), 'htf1ZG8n', 5, '0YkLBRcL', 1, 'Finalizado', 'flashscore:lYefSZkm', null),
    ('Round of 64', to_timestamp(1778695200), 'UivlpDFj', 3, 'xGzp4Y6M', 1, 'Finalizado', 'flashscore:tYZkWriL', null),
    ('Round of 64', to_timestamp(1778695200), 'xpEQROic', 2, 'vi2HGHD9', 0, 'Finalizado', 'flashscore:xIzLQMEr', null),
    ('Round of 64', to_timestamp(1778695200), 'rLxJCnun', 2, '80YOwe3s', 3, 'Finalizado', 'flashscore:YmtlCNak', null),
    ('Round of 64', to_timestamp(1778695200), 'ABzlxx6b', 2, 'KUOGKU9d', 1, 'Finalizado', 'flashscore:v5ZZvDZh', null),
    ('Round of 64', to_timestamp(1778695200), 'Q9LkDTIK', 0, '8Aa1uTgO', 1, 'Finalizado', 'flashscore:IexyNvE7', null),
    ('Round of 64', to_timestamp(1778695200), 'KlTJcA9h', 4, 'lKmgewOi', 1, 'Finalizado', 'flashscore:tEqdA1U1', null),
    ('Round of 64', to_timestamp(1778695200), 'vqcFJD69', 0, 'l6WLSjW7', 1, 'Finalizado', 'flashscore:nVxrwi45', null),
    ('Round of 64', to_timestamp(1778698800), 'rFpUSBAt', 1, 'MsFyKsuH', 2, 'Finalizado', 'flashscore:Mof2QDKa', null),
    ('Round of 64', to_timestamp(1778698800), 'tzp5WYWr', 7, '2JfV3Tkp', 0, 'Finalizado', 'flashscore:IN6qoUBT', null),
    ('Round of 64', to_timestamp(1778709600), 'UFHCxt63', 1, 'hzkwStSR', 0, 'Finalizado', 'flashscore:prvTO0qe', null),
    ('Round of 64', to_timestamp(1778709600), 'nsHwaO27', 0, 'v9t6hy8A', 1, 'Finalizado', 'flashscore:UBcAOikC', null),
    ('Round of 64', to_timestamp(1778709600), '06ZEi6WG', 2, '8bRFbCUq', 1, 'Finalizado', 'flashscore:8KyrY4M8', null),
    ('Round of 64', to_timestamp(1778709600), 'p2CDqdza', 3, 'n5wgMug6', 0, 'Finalizado', 'flashscore:xx1IMVJO', null),
    ('Round of 64', to_timestamp(1778781600), 'j5gH3FnQ', 2, 'jPI8wMjc', 3, 'Finalizado', 'flashscore:hlyStZ4t', null),
    ('Round of 32', to_timestamp(1779904800), '80YOwe3s', 0, 'UivlpDFj', 2, 'Finalizado', 'flashscore:UJPvdGCt', null),
    ('Round of 64', to_timestamp(1779904800), 'rTenNqt2', 3, 'hMwKDraM', 0, 'Finalizado', 'flashscore:OvlMkM1L', null),
    ('Round of 32', to_timestamp(1779904800), 'ABzlxx6b', 1, 'lhPk8MMq', 4, 'Finalizado', 'flashscore:dU3sReD6', null),
    ('Round of 32', to_timestamp(1779906600), '8InmcPIF', 3, 'riGXKNPA', 0, 'Finalizado', 'flashscore:Q3p7sHcm', null),
    ('Round of 32', to_timestamp(1779913800), '8Aa1uTgO', 2, 'v9t6hy8A', 0, 'Finalizado', 'flashscore:KOOZ4BeB', null),
    ('Round of 32', to_timestamp(1779917400), 'fHiUlG3I', 1, 'MmwIIKP9', 0, 'Finalizado', 'flashscore:Us2kPZsJ', null),
    ('Round of 32', to_timestamp(1779919200), '2kWAeupM', 2, 'UFHCxt63', 0, 'Finalizado', 'flashscore:E7kVyDRO', null),
    ('Round of 32', to_timestamp(1779919200), 'tzp5WYWr', 0, 'b18FMqgM', 2, 'Finalizado', 'flashscore:xr47JAA4', null),
    ('Round of 32', to_timestamp(1779921000), '06ZEi6WG', 0, 'tbHEpGs4', 1, 'Finalizado', 'flashscore:voNJ8gdn', null),
    ('Round of 32', to_timestamp(1779922800), 'xpEQROic', 2, 'p2CDqdza', 1, 'Finalizado', 'flashscore:CbLR6XQb', null),
    ('Round of 32', to_timestamp(1779994800), 'tzr2c1F9', 3, 'jPI8wMjc', 1, 'Finalizado', 'flashscore:6snNwZdC', null),
    ('Round of 32', to_timestamp(1779994800), 'l6WLSjW7', 2, 'MJMWMFRI', 1, 'Finalizado', 'flashscore:ABtfhYB5', null),
    ('Round of 32', to_timestamp(1779998400), 'ObnQqNUk', 8, 'KlTJcA9h', 0, 'Finalizado', 'flashscore:2ownffsg', null),
    ('Round of 32', to_timestamp(1780002000), 'htf1ZG8n', 1, '4xVVf8gB', 0, 'Finalizado', 'flashscore:jkrAljBU', null),
    ('Round of 32', to_timestamp(1780003800), 'riL9CeMs', 5, 'MsFyKsuH', 0, 'Finalizado', 'flashscore:dlfymwzQ', null),
    ('Round of 32', to_timestamp(1780149600), 'GKpN8J07', 0, 'GM2EGpIu', 1, 'Finalizado', 'flashscore:rPv2jCtI', null),
    ('Round of 32', to_timestamp(1783360800), 'rTenNqt2', 0, 'QNUAmMz8', 3, 'Finalizado', 'flashscore:bHrFueSa', null),
    ('Round of 16', to_timestamp(1784574000), 'UivlpDFj', 0, 'fHiUlG3I', 1, 'Finalizado', 'flashscore:SWx0ZlR1', null),
    ('Round of 16', to_timestamp(1784584800), 'b18FMqgM', 1, '8Aa1uTgO', 0, 'Finalizado', 'flashscore:lOrMtXYR', null),
    ('Round of 16', to_timestamp(1784588400), 'ObnQqNUk', 1, 'GM2EGpIu', 0, 'Finalizado', 'flashscore:KQPochJ8', null),
    ('Round of 16', to_timestamp(1784662200), '2kWAeupM', 2, 'riL9CeMs', 1, 'Finalizado', 'flashscore:xQEPkABr', null),
    ('Round of 16', to_timestamp(1784674800), 'xpEQROic', 0, 'tbHEpGs4', 1, 'Finalizado', 'flashscore:6sOgeWmL', null),
    ('Round of 16', to_timestamp(1784681100), 'htf1ZG8n', 0, 'QNUAmMz8', 1, 'Finalizado', 'flashscore:lppw6WU0', null),
    ('Round of 16', to_timestamp(1784757600), '8InmcPIF', 0, 'lhPk8MMq', 2, 'Finalizado', 'flashscore:GApErg4F', null),
    ('Round of 16', to_timestamp(1784759400), 'tzr2c1F9', 2, 'l6WLSjW7', 1, 'Finalizado', 'flashscore:K6ZiyBdk', null),
    ('Quarter-finals', to_timestamp(1791838800), 'ObnQqNUk', 0, 'lhPk8MMq', 2, 'Finalizado', 'flashscore:fDg782ng', null),
    ('Quarter-finals', to_timestamp(1792022400), 'fHiUlG3I', 1, 'tzr2c1F9', 1, 'Finalizado', 'flashscore:xhkfJJ0B', null),
    ('Quarter-finals', to_timestamp(1792101600), 'b18FMqgM', 1, '2kWAeupM', 2, 'Finalizado', 'flashscore:bslvN11n', null),
    ('Quarter-finals', to_timestamp(1792188000), 'tbHEpGs4', 2, 'QNUAmMz8', 1, 'Finalizado', 'flashscore:z5AM4KoI', null),
    ('Quarter-finals', to_timestamp(1792530000), 'lhPk8MMq', 2, 'ObnQqNUk', 3, 'Finalizado', 'flashscore:Sv7E6tH5', null),
    ('Quarter-finals', to_timestamp(1792533600), 'tzr2c1F9', 0, 'fHiUlG3I', 1, 'Finalizado', 'flashscore:pIh2HcVN', null),
    ('Quarter-finals', to_timestamp(1792620000), 'QNUAmMz8', 0, 'tbHEpGs4', 1, 'Finalizado', 'flashscore:8I8U2bGU', null),
    ('Quarter-finals', to_timestamp(1792706400), '2kWAeupM', 1, 'b18FMqgM', 3, 'Finalizado', 'flashscore:4vinLuWb', null),
    ('Semi-finals', to_timestamp(1793743200), 'tbHEpGs4', 0, 'b18FMqgM', 0, 'Finalizado', 'flashscore:vqWM9Cdn', null),
    ('Semi-finals', to_timestamp(1793831400), 'fHiUlG3I', 3, 'lhPk8MMq', 1, 'Finalizado', 'flashscore:G6h5iVtI', null),
    ('Semi-finals', to_timestamp(1794097800), 'b18FMqgM', 3, 'tbHEpGs4', 2, 'Finalizado', 'flashscore:QaUU7jRb', null),
    ('Semi-finals', to_timestamp(1794146400), 'lhPk8MMq', 2, 'fHiUlG3I', 1, 'Finalizado', 'flashscore:OWeDk9BU', null),
    ('Final', to_timestamp(1794443400), 'b18FMqgM', 1, 'fHiUlG3I', 3, 'Finalizado', 'flashscore:ldxK5ffA', null),
    ('Final', to_timestamp(1794769200), 'fHiUlG3I', null, 'b18FMqgM', null, 'Agendado', 'flashscore:M9zS3YOM', null)
) as v(grupo, data, casa, pc, fora, pv, status, link, obs)
join fs_time fc on fc.fs = v.casa
join fs_time fv on fv.fs = v.fora
cross join (select id from competicoes where nome = 'Copa do Brasil Feminina') c
where not exists (select 1 from jogos j where j.linkdetalhes = v.link);

-- Conferência
select c.id as competicao, c.nome,
       (select count(*) from jogos j where j.competicaoid = c.id) as jogos,
       (select count(distinct t) from jogos j, unnest(array[j.timecasaid, j.timevisitanteid]) t
         where j.competicaoid = c.id) as times
from competicoes c where c.nome = 'Copa do Brasil Feminina';

commit;
