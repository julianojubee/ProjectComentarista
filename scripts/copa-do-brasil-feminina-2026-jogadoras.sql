-- Jogadoras dos 43 times criados para a Copa do Brasil Feminina 2026, do Flashscore.
-- O Flashscore não publica elenco desses times: as jogadoras saem das súmulas (gol,
-- cartão, pênalti) dos jogos de 2026 de cada time, e só entra quem o perfil dela no
-- Flashscore ainda dá como jogadora do clube. Posição e nascimento vêm do perfil.
-- Elencos parciais: quem não marcou nem levou cartão não aparece.
--
-- Chave: observacoes = 'Importada do Flashscore (id ...)' — é por ela que o
-- "Reimportar dados" (FlashscoreService) acha a jogadora. Os times são achados pelo
-- nome criado em copa-do-brasil-feminina-2026-flashscore.sql (rodar aquele antes).
-- Idempotente; aborta se algum time não existir.
--
-- Rodar no servidor:
--   sudo -u postgres psql -d projectcomentarista -v ON_ERROR_STOP=1 -f copa-do-brasil-feminina-2026-jogadoras.sql

begin;

create temp table fs_jogadora on commit drop as
select v.time_nome, v.nome, v.posicao, v.nasc, v.obs, t.id as timeid
from (values
    ('3B da Amazônia W', 'Alanna Larissa Carvalho', 'Atacante', date '1990-03-10', 'Importada do Flashscore (id GC1BzGot)'),
    ('3B da Amazônia W', 'Bárbara', 'Meia', date '2002-06-13', 'Importada do Flashscore (id YuR0tvU9)'),
    ('3B da Amazônia W', 'Carla', 'Atacante', date '1991-06-08', 'Importada do Flashscore (id MoMzX1Rs)'),
    ('3B da Amazônia W', 'Carol', 'Meia', date '2005-06-01', 'Importada do Flashscore (id ANJtsaMI)'),
    ('3B da Amazônia W', 'Maria Vitoria', 'Atacante', date '2002-07-11', 'Importada do Flashscore (id I3NUUQ4N)'),
    ('3B da Amazônia W', 'Nainara Lima', 'Defensor', date '1997-06-12', 'Importada do Flashscore (id xQV6x92c)'),
    ('3B da Amazônia W', 'Paulinha', 'Atacante', date '1992-09-24', 'Importada do Flashscore (id Y7XrgiQG)'),
    ('3B da Amazônia W', 'Petra Cabrera', 'Defensor', date '1990-05-19', 'Importada do Flashscore (id fiUfPlXa)'),
    ('3B da Amazônia W', 'Vitorinha', 'Meia', date '1999-08-14', 'Importada do Flashscore (id 2qNYCs8A)'),
    ('Araguari W', 'Ana Rodrigues', 'Meia', date '2005-12-20', 'Importada do Flashscore (id YFkkXZod)'),
    ('Araguari W', 'Gisele Costa', 'Meia', date '2002-12-13', 'Importada do Flashscore (id QR5Gnt2C)'),
    ('Araguari W', 'Malu', 'Defensor', date '2004-10-22', 'Importada do Flashscore (id bu4OpKWO)'),
    ('Araguari W', 'Stephany Victoria de Farias', 'Meia', date '2006-06-26', 'Importada do Flashscore (id t8FLm8PM)'),
    ('Atlético-PI W', 'Ana Cunha', '', date '1996-05-23', 'Importada do Flashscore (id zJ8hd1HO)'),
    ('Atlético-PI W', 'Cris', 'Meia', date '1985-12-12', 'Importada do Flashscore (id xnDBDgm1)'),
    ('Atlético-PI W', 'Daniele', '', date '2000-04-27', 'Importada do Flashscore (id Ye1jvZ2D)'),
    ('Atlético-PI W', 'Duda', 'Defensor', date '2003-06-09', 'Importada do Flashscore (id S8gFpxc6)'),
    ('Atlético-PI W', 'Dulce Quitana', 'Meia', date '1989-02-06', 'Importada do Flashscore (id MTrfWyMQ)'),
    ('Atlético-PI W', 'Edna Baiana', 'Meia', date '1988-03-29', 'Importada do Flashscore (id xl2E4B5e)'),
    ('Atlético-PI W', 'Eduarda Balbino', 'Atacante', date '2001-05-01', 'Importada do Flashscore (id 2q7mRDWj)'),
    ('Atlético-PI W', 'Geovana Rocha', '', null, 'Importada do Flashscore (id boufrGoQ)'),
    ('Atlético-PI W', 'Giovana', 'Defensor', date '1987-01-30', 'Importada do Flashscore (id KhxDu5Rq)'),
    ('Atlético-PI W', 'Grazi da Silva', 'Goleiro', date '2005-10-10', 'Importada do Flashscore (id n90A52Gc)'),
    ('Atlético-PI W', 'Lene', 'Meia', date '1991-10-29', 'Importada do Flashscore (id Mcev0P1D)'),
    ('Atlético-PI W', 'Leticia Pires', 'Meia', date '2000-02-10', 'Importada do Flashscore (id O8CbaMSM)'),
    ('Atlético-PI W', 'Lilian', 'Atacante', date '1996-03-07', 'Importada do Flashscore (id b3vcYX69)'),
    ('Atlético-PI W', 'Livia Tavares', 'Atacante', date '2002-01-23', 'Importada do Flashscore (id p0dCEJef)'),
    ('Atlético-PI W', 'Luciana', 'Meia', date '1988-07-10', 'Importada do Flashscore (id KzzDQpQf)'),
    ('Atlético-PI W', 'Ludymila Almeida', 'Defensor', date '1999-08-12', 'Importada do Flashscore (id GbHEFhPp)'),
    ('Atlético-PI W', 'Maria Eduarda', 'Meia', date '2004-04-17', 'Importada do Flashscore (id nm9Oiy3k)'),
    ('Atlético-PI W', 'Natalinha', 'Meia', date '1999-12-25', 'Importada do Flashscore (id W6J7sqJN)'),
    ('Atlético-PI W', 'Nenê', 'Meia', date '1988-07-20', 'Importada do Flashscore (id EDgNVEts)'),
    ('Atlético-PI W', 'Samanta Martins', '', null, 'Importada do Flashscore (id SQvSu2y3)'),
    ('Atlético-PI W', 'Steffany', 'Defensor', date '2002-12-24', 'Importada do Flashscore (id xbJLLoGO)'),
    ('Atlético-PI W', 'Suellen Rincon', 'Defensor', date '1992-03-05', 'Importada do Flashscore (id 8OlJ3toA)'),
    ('Atlético-PI W', 'Tabatha', 'Atacante', date '1996-03-29', 'Importada do Flashscore (id nojO1fXN)'),
    ('Atlético-PI W', 'Thalita', 'Defensor', date '1999-06-02', 'Importada do Flashscore (id EwVscXKU)'),
    ('Atlético-PI W', 'Vanessa Palacios', 'Meia', date '2000-08-18', 'Importada do Flashscore (id xhb72688)'),
    ('Ação W', 'Cynthia', 'Defensor', date '1996-10-01', 'Importada do Flashscore (id 8jwTAwLk)'),
    ('Ação W', 'Evelyn Santos', '', date '2004-02-10', 'Importada do Flashscore (id 48w7UIsg)'),
    ('Ação W', 'India', 'Defensor', date '1994-06-15', 'Importada do Flashscore (id CIdWA4Zk)'),
    ('Ação W', 'Jessica Marafon', 'Defensor', date '1998-02-10', 'Importada do Flashscore (id ALKupExi)'),
    ('Ação W', 'Juliana Ronaldinha', 'Atacante', date '1994-02-05', 'Importada do Flashscore (id Ye50ALHN)'),
    ('Ação W', 'Kelly Becker', '', date '2000-10-01', 'Importada do Flashscore (id lSRKaMZ1)'),
    ('Ação W', 'Ketelin Ferreira', 'Atacante', date '2004-10-04', 'Importada do Flashscore (id C4awWHCE)'),
    ('Ação W', 'Kethilyn Dias', 'Meia', date '2004-03-20', 'Importada do Flashscore (id bkgcmR0L)'),
    ('Ação W', 'Magna', 'Meia', date '1997-04-13', 'Importada do Flashscore (id lUWbZ6q8)'),
    ('Ação W', 'Natasha Sorriso', 'Meia', date '1998-03-18', 'Importada do Flashscore (id QZXDXY36)'),
    ('Ação W', 'Taissa', 'Meia', date '2002-08-04', 'Importada do Flashscore (id EkZRIsLr)'),
    ('Ação W', 'Vandria Flor', 'Goleiro', date '1998-03-01', 'Importada do Flashscore (id dGe9KqGs)'),
    ('Brasil de Farroupilha W', 'Ana Rocha', 'Atacante', date '2003-11-13', 'Importada do Flashscore (id b5i264Db)'),
    ('Brasil de Farroupilha W', 'Andressa', 'Meia', date '2002-10-26', 'Importada do Flashscore (id YJyGhUXb)'),
    ('Brasil de Farroupilha W', 'Caroline Goncalves', '', null, 'Importada do Flashscore (id Q3BiXfjB)'),
    ('Brasil de Farroupilha W', 'Emmily Karla', 'Atacante', date '2001-06-20', 'Importada do Flashscore (id SK56zMgJ)'),
    ('Brasil de Farroupilha W', 'Fernanda Miranda', 'Meia', date '2006-10-19', 'Importada do Flashscore (id 8SQPu7dd)'),
    ('Brasil de Farroupilha W', 'Geovana Moreno', 'Meia', date '2003-11-11', 'Importada do Flashscore (id E5BLwr95)'),
    ('Brasil de Farroupilha W', 'Karol', 'Meia', date '2001-12-10', 'Importada do Flashscore (id 8d4f7aGr)'),
    ('Brasil de Farroupilha W', 'Mafê', 'Defensor', date '2004-01-19', 'Importada do Flashscore (id nFa7rucO)'),
    ('Brasil de Farroupilha W', 'Maju', 'Meia', date '2003-11-20', 'Importada do Flashscore (id Oxbo2TAj)'),
    ('Brasil de Farroupilha W', 'Milenna Rincon', 'Defensor', date '2006-08-05', 'Importada do Flashscore (id CWq2vi3k)'),
    ('Brasil de Farroupilha W', 'Priscila Alemoa', 'Defensor', date '2005-09-28', 'Importada do Flashscore (id Q7m4f3gm)'),
    ('Brasil de Farroupilha W', 'Yasmin Oliveira', 'Defensor', date '2003-07-04', 'Importada do Flashscore (id ldqvqNMt)'),
    ('Ceará W', 'Bia Alves', 'Meia', date '2004-03-24', 'Importada do Flashscore (id r3CBPzbN)'),
    ('Ceará W', 'Dri', 'Atacante', date '1994-04-05', 'Importada do Flashscore (id C6xkxEHr)'),
    ('Ceará W', 'Edna', 'Meia', date '1991-05-31', 'Importada do Flashscore (id UerNHMto)'),
    ('Ceará W', 'Emilly Kaillany', 'Meia', date '2004-02-24', 'Importada do Flashscore (id A7Lbz87d)'),
    ('Ceará W', 'Jady', 'Atacante', date '1991-04-17', 'Importada do Flashscore (id dfChdZ8E)'),
    ('Ceará W', 'Leidiane', 'Meia', date '1998-11-09', 'Importada do Flashscore (id Mw5b7b3n)'),
    ('Ceará W', 'Luzia', 'Atacante', date '1999-07-18', 'Importada do Flashscore (id 8QqlqM9l)'),
    ('Coritiba W', 'Ana Jessica', 'Meia', date '1998-02-06', 'Importada do Flashscore (id xdvOvAOk)'),
    ('Coritiba W', 'Brendha Patricia', 'Atacante', date '2002-04-06', 'Importada do Flashscore (id Gl6lVaoq)'),
    ('Coritiba W', 'Camylle Pecla', 'Atacante', date '2005-03-19', 'Importada do Flashscore (id zZ0YNAX9)'),
    ('Coritiba W', 'Eduarda', 'Meia', date '2003-07-08', 'Importada do Flashscore (id 6Jz0SZ86)'),
    ('Coritiba W', 'Iasmyn', 'Meia', date '2005-04-07', 'Importada do Flashscore (id j7S3VqE0)'),
    ('Coritiba W', 'Joyce', 'Meia', date '2003-11-02', 'Importada do Flashscore (id YqmdhF9I)'),
    ('Coritiba W', 'Julia Correia', 'Atacante', date '2002-10-31', 'Importada do Flashscore (id v5hR3uJq)'),
    ('Coritiba W', 'Julia Oliveira', 'Atacante', date '1999-02-04', 'Importada do Flashscore (id jFYChcwJ)'),
    ('Coritiba W', 'Madu Silva', 'Defensor', date '2010-01-21', 'Importada do Flashscore (id 2kzE8nWa)'),
    ('Coritiba W', 'Maria Mendes', 'Meia', date '2004-04-03', 'Importada do Flashscore (id ERjYjN4c)'),
    ('Coritiba W', 'Nicolly Santos', 'Meia', date '2007-08-29', 'Importada do Flashscore (id C0cuTGHE)'),
    ('Coritiba W', 'Thai', 'Meia', date '2001-02-21', 'Importada do Flashscore (id jZR6eAFJ)'),
    ('Coritiba W', 'Thamirys', 'Atacante', date '1997-08-18', 'Importada do Flashscore (id v1gVwmNA)'),
    ('Criciúma W', 'Greice Behm', 'Meia', date '1988-04-13', 'Importada do Flashscore (id S6CfsjJH)'),
    ('Criciúma W', 'Luana Napoli', 'Defensor', date '2005-08-05', 'Importada do Flashscore (id v9hlbl95)'),
    ('Criciúma W', 'Maria Moura', 'Meia', date '2003-08-12', 'Importada do Flashscore (id QDQsYtmJ)'),
    ('Criciúma W', 'Maria Paixao', 'Atacante', date '2011-02-10', 'Importada do Flashscore (id jXwpnmuC)'),
    ('Criciúma W', 'Miriam', 'Meia', date '1996-08-19', 'Importada do Flashscore (id v1nJY4Hf)'),
    ('Criciúma W', 'Thamires Portelo', 'Goleiro', date '2005-10-28', 'Importada do Flashscore (id xGQkDawo)'),
    ('Doce Mel W', 'Alana Silva', '', null, 'Importada do Flashscore (id rkFXKLLs)'),
    ('Doce Mel W', 'Cristina Lima', 'Meia', date '1998-02-02', 'Importada do Flashscore (id 8U1pezft)'),
    ('Doce Mel W', 'Flavia', 'Meia', date '2000-05-08', 'Importada do Flashscore (id bDumCthJ)'),
    ('Doce Mel W', 'Gabriela Pereira de Souza', 'Meia', date '2001-04-24', 'Importada do Flashscore (id I3PDmFXH)'),
    ('Doce Mel W', 'Jessica', 'Atacante', date '1991-11-02', 'Importada do Flashscore (id j1ToQOmd)'),
    ('Doce Mel W', 'Layla Silva', 'Meia', date '1999-12-27', 'Importada do Flashscore (id ENQ2jjTO)'),
    ('Galvez W', 'Rhyanna Martins', 'Meia', date '2009-05-23', 'Importada do Flashscore (id xAkD8ab3)'),
    ('Galvez W', 'Rosalia Aliaga', 'Meia', date '1999-04-27', 'Importada do Flashscore (id bPwM6wTF)'),
    ('Guarani de Paripueira W', 'Andressa Silva', 'Meia', date '2002-05-20', 'Importada do Flashscore (id tb42qGk3)'),
    ('Guarani de Paripueira W', 'Fabia Monicelly', 'Atacante', date '2010-01-27', 'Importada do Flashscore (id jXgnq7eK)'),
    ('Guarani de Paripueira W', 'Maria Eduarda Gonçalves', '', date '2003-02-26', 'Importada do Flashscore (id 06uIwoJs)'),
    ('Heips W', 'Dayane Leite', 'Defensor', date '2007-12-19', 'Importada do Flashscore (id UoXYZ2I6)'),
    ('Heips W', 'Everton Jade', 'Meia', date '2006-04-02', 'Importada do Flashscore (id prcKsN5j)'),
    ('Heips W', 'Jenifer Fidelis Marques da Silva', '', date '2003-12-08', 'Importada do Flashscore (id OvXEKs7N)'),
    ('Ipojuca W', 'Jaziane Reis', 'Meia', date '2004-11-11', 'Importada do Flashscore (id 2kdsKWDU)'),
    ('Ipojuca W', 'Karine Silva', 'Defensor', date '1999-01-15', 'Importada do Flashscore (id rHyv2ii5)'),
    ('Ipojuca W', 'Marcelinha', 'Defensor', date '2001-09-26', 'Importada do Flashscore (id xGbnyPjU)'),
    ('Itabirito W', 'Aninha', 'Meia', date '1989-04-21', 'Importada do Flashscore (id zHXfQz4h)'),
    ('Itabirito W', 'Ary', 'Atacante', date '1996-11-24', 'Importada do Flashscore (id YF1TIUV7)'),
    ('Itabirito W', 'Beatriz', 'Meia', date '1997-12-10', 'Importada do Flashscore (id fTbWrEpT)'),
    ('Itabirito W', 'Bruna', 'Atacante', date '2004-06-21', 'Importada do Flashscore (id 4YbwuFad)'),
    ('Itabirito W', 'Bruna Marques', 'Atacante', date '2002-06-05', 'Importada do Flashscore (id E1LLSkoD)'),
    ('Itabirito W', 'Camila', 'Defensor', date '1989-07-17', 'Importada do Flashscore (id EcJwlQLl)'),
    ('Itabirito W', 'Flavia Gil', 'Defensor', date '1987-12-31', 'Importada do Flashscore (id 0OUYzkj7)'),
    ('Itabirito W', 'Giovanna', 'Defensor', date '2001-03-12', 'Importada do Flashscore (id OEVicMeQ)'),
    ('Itabirito W', 'Hilary Vergara', 'Defensor', date '1999-08-20', 'Importada do Flashscore (id ziCLhp8N)'),
    ('Itabirito W', 'Juliana', 'Atacante', date '1998-01-30', 'Importada do Flashscore (id 4AIA9KHP)'),
    ('Itabirito W', 'Laura De La Torre', 'Defensor', date '1999-12-07', 'Importada do Flashscore (id ncGYZL2T)'),
    ('Itabirito W', 'Luana Rodrigues', 'Meia', date '1998-08-04', 'Importada do Flashscore (id Q5jrSEgG)'),
    ('Itabirito W', 'Mimi', 'Defensor', date '1991-11-20', 'Importada do Flashscore (id zkH3maeN)'),
    ('Itabirito W', 'Vania', 'Atacante', date '2002-06-27', 'Importada do Flashscore (id tzMxC1NG)'),
    ('Itabirito W', 'Vero Marques', 'Atacante', date '1996-09-06', 'Importada do Flashscore (id z5VxUFZk)'),
    ('Itabirito W', 'Érica Gomes', 'Atacante', date '1997-01-08', 'Importada do Flashscore (id 8Y96UvKf)'),
    ('Itacoatiara W', 'Beatriz Silva', 'Meia', date '1989-12-06', 'Importada do Flashscore (id hYyizOJE)'),
    ('Itacoatiara W', 'Reh', 'Defensor', date '1995-09-20', 'Importada do Flashscore (id SWyUFDz8)'),
    ('Itacoatiara W', 'Simite', 'Meia', date '2005-09-08', 'Importada do Flashscore (id YeN77lO9)'),
    ('Itacoatiara W', 'Tayna', 'Atacante', date '2003-07-03', 'Importada do Flashscore (id 0l6ahU03)'),
    ('Itapuense W', 'Lorena Laisla', '', null, 'Importada do Flashscore (id zXeMIeCc)'),
    ('Itapuense W', 'Luiza Rayane', '', null, 'Importada do Flashscore (id rw9zehKj)'),
    ('Juventude-SE W', 'Laís Fernanda', '', date '1998-12-27', 'Importada do Flashscore (id OY53uUmU)'),
    ('Mauaense W', 'Ana Santos', 'Defensor', date '2005-07-01', 'Importada do Flashscore (id nczXDwI8)'),
    ('Mauaense W', 'Lari', 'Defensor', date '1999-02-07', 'Importada do Flashscore (id GjisbwTa)'),
    ('Mauaense W', 'Milena Oliveira', 'Meia', date '2005-08-11', 'Importada do Flashscore (id IPEkescf)'),
    ('Minas Brasília W', 'Bia Batista', 'Defensor', date '1999-03-12', 'Importada do Flashscore (id WjiV6CCC)'),
    ('Minas Brasília W', 'Carioca Michele', 'Atacante', date '1990-01-21', 'Importada do Flashscore (id SWT2K3aE)'),
    ('Minas Brasília W', 'Cynthia Monserrath Ayala Florentin', 'Meia', date '2002-03-20', 'Importada do Flashscore (id bN4a3YQH)'),
    ('Minas Brasília W', 'Gaby', '', date '2001-05-08', 'Importada do Flashscore (id zJ05rC5U)'),
    ('Minas Brasília W', 'Hadrielen Gomes', 'Meia', date '1996-11-28', 'Importada do Flashscore (id rXDbBEKj)'),
    ('Minas Brasília W', 'Jayanne', 'Meia', date '1991-09-16', 'Importada do Flashscore (id rsy3OEY4)'),
    ('Minas Brasília W', 'Manu', 'Meia', date '2002-03-06', 'Importada do Flashscore (id d4NAwgfQ)'),
    ('Minas Brasília W', 'Mariana Pires', 'Defensor', date '1988-01-05', 'Importada do Flashscore (id 065Kqaq1)'),
    ('Minas Brasília W', 'Paloma', 'Meia', date '1994-09-19', 'Importada do Flashscore (id j5adgYSr)'),
    ('Minas Brasília W', 'Rafa Barros', 'Defensor', date '1993-12-04', 'Importada do Flashscore (id rVbQQs1T)'),
    ('Minas Brasília W', 'Rayla', 'Atacante', date '2000-04-07', 'Importada do Flashscore (id 4pqHMnr2)'),
    ('Minas Brasília W', 'Rhayssa Maria da Silva Oliveira', 'Defensor', date '2001-08-19', 'Importada do Flashscore (id fTGJNQYg)'),
    ('Pantanal W', 'Belinha', 'Meia', date '1999-01-14', 'Importada do Flashscore (id x463rU4L)'),
    ('Pantanal W', 'Camila Belem', 'Defensor', date '2001-05-31', 'Importada do Flashscore (id ABVLke7E)'),
    ('Pantanal W', 'Carolzinha', 'Atacante', date '1998-11-08', 'Importada do Flashscore (id bmKpX70f)'),
    ('Pantanal W', 'Emanuelle Cristaldo', 'Meia', date '1999-12-29', 'Importada do Flashscore (id lvhsSxET)'),
    ('Pantanal W', 'Gabrielle Jesus', 'Meia', date '1997-06-12', 'Importada do Flashscore (id ziIvN3ge)'),
    ('Pantanal W', 'Hericka Sorriso', 'Defensor', date '1998-01-06', 'Importada do Flashscore (id 4IWhlfxS)'),
    ('Pantanal W', 'Milena', 'Atacante', date '1998-08-07', 'Importada do Flashscore (id 8OQZ9LO7)'),
    ('Pantanal W', 'Sabrina', 'Defensor', date '2004-04-01', 'Importada do Flashscore (id 6VQRjs75)'),
    ('Pantanal W', 'Silvani', 'Meia', date '1994-05-08', 'Importada do Flashscore (id ETZOBrGP)'),
    ('Pantanal W', 'Vanice', 'Atacante', date '2003-12-17', 'Importada do Flashscore (id v1EHlCM7)'),
    ('Paraíso EC W', 'Ane Caroline Pereira', 'Meia', date '2007-10-21', 'Importada do Flashscore (id 2V3iOKyo)'),
    ('Paraíso EC W', 'Esquerdinha', 'Meia', date '2000-08-04', 'Importada do Flashscore (id roNKTtEN)'),
    ('Paraíso EC W', 'Isabrenda', 'Meia', date '2001-01-19', 'Importada do Flashscore (id dzIRIh7M)'),
    ('Paraíso EC W', 'Leticia Rincon', 'Meia', date '2003-11-20', 'Importada do Flashscore (id 6NYK2D97)'),
    ('Paraíso EC W', 'Sebá', 'Defensor', date '2000-08-21', 'Importada do Flashscore (id UmWWAw9o)'),
    ('Paraíso EC W', 'Tauana', 'Meia', date '1994-06-19', 'Importada do Flashscore (id K6d80WIE)'),
    ('Paysandu W', 'Alê', 'Atacante', date '2001-12-14', 'Importada do Flashscore (id hvVyT7K6)'),
    ('Paysandu W', 'Andrea Botelho', 'Meia', date '2000-08-06', 'Importada do Flashscore (id bFCL1UXc)'),
    ('Paysandu W', 'Brenda Pinho', 'Defensor', date '2001-05-12', 'Importada do Flashscore (id jiOnn74h)'),
    ('Paysandu W', 'Irley', 'Atacante', date '1994-11-21', 'Importada do Flashscore (id EcsCoFPF)'),
    ('Paysandu W', 'Perrote', 'Defensor', date '1988-10-07', 'Importada do Flashscore (id MN0i57d3)'),
    ('Paysandu W', 'Rato Alessandra', 'Meia', date '1993-07-28', 'Importada do Flashscore (id U5oFpoT1)'),
    ('Paysandu W', 'Stephany', 'Meia', date '2003-06-29', 'Importada do Flashscore (id 6saFqoi4)'),
    ('Peñarol W', 'Cecilia da Silva Cascaes', 'Defensor', date '2005-08-29', 'Importada do Flashscore (id 0E1bGaA6)'),
    ('Planalto EC W', 'Jhulian', 'Meia', date '2001-08-28', 'Importada do Flashscore (id UDVtKoBN)'),
    ('Planalto EC W', 'Marcelly Vale', 'Atacante', date '1996-11-11', 'Importada do Flashscore (id ze062c2E)'),
    ('Planalto EC W', 'Sabryna Vasconcelos', 'Meia', date '2006-05-01', 'Importada do Flashscore (id 46f4OZd2)'),
    ('Planalto EC W', 'Thaina', 'Atacante', date '2002-07-21', 'Importada do Flashscore (id W2VQTJRF)'),
    ('Portuguesa-AP W', 'Juliana Goncalves', 'Atacante', date '2000-06-01', 'Importada do Flashscore (id Wdhc60cM)'),
    ('Portuguesa-AP W', 'Rafaela Pantoja', 'Meia', date '2002-02-11', 'Importada do Flashscore (id W2cSH9zq)'),
    ('Prosperidade W', 'Russinha', 'Atacante', null, 'Importada do Flashscore (id C6Cqzx3l)'),
    ('Pérolas Negras W', 'Ellen Lopez', 'Defensor', date '2001-03-10', 'Importada do Flashscore (id 2sWG5ZPQ)'),
    ('Pérolas Negras W', 'Geisi', 'Meia', date '2001-05-23', 'Importada do Flashscore (id xrFEWSGN)'),
    ('Pérolas Negras W', 'Jeniffer', 'Defensor', date '2004-07-15', 'Importada do Flashscore (id KpP3TZqU)'),
    ('Pérolas Negras W', 'Juliana Ramos', 'Atacante', date '2000-04-04', 'Importada do Flashscore (id xbuogZ8t)'),
    ('Pérolas Negras W', 'Leandra Abrahao Gonçalves', 'Atacante', date '2002-10-19', 'Importada do Flashscore (id rNMGYYIt)'),
    ('Pérolas Negras W', 'Livia Vidal', 'Meia', date '2001-05-18', 'Importada do Flashscore (id f3eMDxr3)'),
    ('Pérolas Negras W', 'Mariana', 'Defensor', date '1994-06-28', 'Importada do Flashscore (id d0R8qAo4)'),
    ('Pérolas Negras W', 'Naireles', 'Meia', date '2003-12-18', 'Importada do Flashscore (id ULoGYmzg)'),
    ('Pérolas Negras W', 'Pamela', 'Atacante', date '1989-09-03', 'Importada do Flashscore (id bm4qYVm9)'),
    ('Pérolas Negras W', 'Sarah', 'Meia', date '2004-06-07', 'Importada do Flashscore (id GjyODU0a)'),
    ('Pérolas Negras W', 'Sofia Sena', 'Meia', date '1994-07-16', 'Importada do Flashscore (id 6ubUUCv2)'),
    ('Pérolas Negras W', 'Yasmin Florio', 'Meia', date '2002-02-20', 'Importada do Flashscore (id ENYb8gEd)'),
    ('R4 EC W', 'Emylle Lais', 'Meia', date '2007-04-09', 'Importada do Flashscore (id UHkSsP2F)'),
    ('R4 EC W', 'Fabiana Pereira', 'Atacante', date '2007-12-01', 'Importada do Flashscore (id ARczt3XR)'),
    ('R4 EC W', 'Maria Alane', '', date '2000-04-02', 'Importada do Flashscore (id rNhOEIzq)'),
    ('R4 EC W', 'Thallita', 'Meia', date '2010-08-05', 'Importada do Flashscore (id z5Vhf0yA)'),
    ('R4 EC W', 'Vitória Aparecida', '', null, 'Importada do Flashscore (id jmdWCd5e)'),
    ('Realidade Jovem W', 'Ingrid', '', date '2005-02-13', 'Importada do Flashscore (id hYR3FaWj)'),
    ('Remo W', 'Milena Queiroz', 'Defensor', date '1993-10-24', 'Importada do Flashscore (id 0baYTK3L)'),
    ('Remo W', 'Natalia Werneck de Oliveira', 'Meia', date '1995-11-13', 'Importada do Flashscore (id OQgPR1qb)'),
    ('Rio Negro-RR W', 'Isamara Costa', 'Meia', date '1995-01-22', 'Importada do Flashscore (id ro3xz08U)'),
    ('Rio Negro-RR W', 'Isla', 'Atacante', date '2005-04-15', 'Importada do Flashscore (id fghMGsM6)'),
    ('Rio Negro-RR W', 'Janete Lima Costa', '', null, 'Importada do Flashscore (id pAsbrFXp)'),
    ('Rio Negro-RR W', 'Lyndyara Mota', 'Defensor', date '1987-10-15', 'Importada do Flashscore (id 0tnOmoTb)'),
    ('Rio Negro-RR W', 'Samira', 'Defensor', date '1998-04-14', 'Importada do Flashscore (id x4jFzYm3)'),
    ('Rio Negro-RR W', 'Vaneza', 'Atacante', date '1998-07-15', 'Importada do Flashscore (id 2NgzeYxl)'),
    ('Rolim de Moura W', 'Jessica Ketllen', 'Meia', date '1997-05-29', 'Importada do Flashscore (id UcgC5eOA)'),
    ('Rolim de Moura W', 'Tainara Santos', 'Defensor', date '2000-04-06', 'Importada do Flashscore (id EmKc9s5s)'),
    ('Rolim de Moura W', 'Tatiane Cardoso', '', date '2006-06-13', 'Importada do Flashscore (id zi6YCVz2)'),
    ('Sampaio Corrêa W', 'Cilene Araújo', 'Meia', date '1988-02-20', 'Importada do Flashscore (id x2XSepuQ)'),
    ('Sampaio Corrêa W', 'Isabelle Santos Ferreira', 'Meia', date '2007-10-03', 'Importada do Flashscore (id IqJNJYiG)'),
    ('Sampaio Corrêa W', 'Islaeny', 'Meia', date '2005-01-03', 'Importada do Flashscore (id MD3gz92D)'),
    ('Sampaio Corrêa W', 'Lara Mariana', 'Meia', date '2007-06-09', 'Importada do Flashscore (id pQJ4sQ9t)'),
    ('Sampaio Corrêa W', 'Larissa', 'Atacante', date '2008-01-19', 'Importada do Flashscore (id QHlnvXyq)'),
    ('Sampaio Corrêa W', 'Mykaela', 'Meia', date '1997-01-27', 'Importada do Flashscore (id 6u8Du4vg)'),
    ('Sport W', 'Andreia', 'Meia', date '2003-08-24', 'Importada do Flashscore (id 6gLdiysS)'),
    ('Sport W', 'Andreza', 'Meia', date '2001-01-30', 'Importada do Flashscore (id 21U7v1U6)'),
    ('Sport W', 'Cabral', 'Meia', date '2005-03-05', 'Importada do Flashscore (id O2ZyDC9a)'),
    ('Sport W', 'Evinha', 'Defensor', date '2002-04-08', 'Importada do Flashscore (id ve9Lik3K)'),
    ('Sport W', 'Ingrid', 'Meia', date '1999-03-19', 'Importada do Flashscore (id zqd3WOw9)'),
    ('Sport W', 'Jucelia', 'Atacante', date '1993-06-06', 'Importada do Flashscore (id WSbIHsTq)'),
    ('Sport W', 'Lamis', 'Meia', date '2004-02-15', 'Importada do Flashscore (id SGBizrkp)'),
    ('Sport W', 'Layza', 'Atacante', date '2003-06-07', 'Importada do Flashscore (id ptpnT3gn)'),
    ('Sport W', 'Leticia Andrade', 'Meia', date '2007-07-19', 'Importada do Flashscore (id IJFZVQnA)'),
    ('Sport W', 'Leticia da Silva', 'Atacante', date '2009-08-24', 'Importada do Flashscore (id A1dKdBm2)'),
    ('Sport W', 'Zai Miuda', 'Atacante', date '1995-02-04', 'Importada do Flashscore (id h8W8s3AR)'),
    ('São José W', 'Emily Martins', 'Defensor', date '2007-04-03', 'Importada do Flashscore (id IekxwMNG)'),
    ('São José W', 'Enylaira Fortunato', 'Meia', date '2007-02-13', 'Importada do Flashscore (id vBwoy0hT)'),
    ('São José W', 'Julia Oliveira', 'Defensor', date '2006-10-16', 'Importada do Flashscore (id SEYuoyAN)'),
    ('São José W', 'Maria Luiza', '', null, 'Importada do Flashscore (id nRu9lwU6)'),
    ('São José W', 'Sarah Santos', 'Atacante', date '2007-01-17', 'Importada do Flashscore (id fcfKRQvi)'),
    ('São José W', 'Thais Mello', 'Meia', date '2007-02-04', 'Importada do Flashscore (id 0dldOJRh)'),
    ('São João-PI W', 'Alice de Souza Soares', 'Meia', date '2006-09-16', 'Importada do Flashscore (id A7cPFNFt)'),
    ('São João-PI W', 'Amanda Castro', 'Meia', date '1993-12-21', 'Importada do Flashscore (id CYAmr1fE)'),
    ('São João-PI W', 'Ana Maranhao', 'Meia', date '1993-11-09', 'Importada do Flashscore (id dlNgyy8s)'),
    ('São João-PI W', 'Bruna', 'Defensor', date '2005-10-24', 'Importada do Flashscore (id jHkJbwJQ)'),
    ('São João-PI W', 'Ducyellen', 'Defensor', null, 'Importada do Flashscore (id EkuYOpUr)'),
    ('São João-PI W', 'Duh Ramos', 'Defensor', date '2000-10-05', 'Importada do Flashscore (id KMb3JMBm)'),
    ('São João-PI W', 'Eduarda Falcão', 'Meia', date '2004-02-28', 'Importada do Flashscore (id tCoSzlW9)'),
    ('São João-PI W', 'Gabi', 'Meia', date '1999-04-03', 'Importada do Flashscore (id j70bprP9)'),
    ('São João-PI W', 'Jaine', 'Defensor', date '1998-01-29', 'Importada do Flashscore (id W4MREJbt)'),
    ('São João-PI W', 'Jaynne Santos', '', null, 'Importada do Flashscore (id QZe2NB8D)'),
    ('São João-PI W', 'Jhenefer', 'Atacante', date '2003-04-07', 'Importada do Flashscore (id GjweZExf)'),
    ('São João-PI W', 'Valéria Silva', 'Defensor', date '2001-04-09', 'Importada do Flashscore (id OGt3Xh76)'),
    ('São João-PI W', 'Vanessa', 'Meia', date '1998-02-05', 'Importada do Flashscore (id dl5PU5ZH)'),
    ('Tiradentes-PA W', 'Laila Costa', 'Atacante', date '2001-02-01', 'Importada do Flashscore (id j5si7uWQ)'),
    ('Tiradentes-PA W', 'Silvane Barbosa', 'Atacante', date '2005-02-19', 'Importada do Flashscore (id AknKwpGk)'),
    ('UD Alagoana W', 'Evila', 'Atacante', date '1999-05-08', 'Importada do Flashscore (id zLL8V4KU)'),
    ('UD Alagoana W', 'Jack Santos', 'Defensor', null, 'Importada do Flashscore (id 0SGFusOc)'),
    ('UD Alagoana W', 'Jaqueline Santos', 'Defensor', date '2003-12-03', 'Importada do Flashscore (id jsun0VLH)'),
    ('UD Alagoana W', 'Luana Vitoria', 'Meia', date '2000-04-19', 'Importada do Flashscore (id tjbiaZAg)'),
    ('UD Alagoana W', 'Luiz Eduardo Miranda', 'Defensor', date '2003-09-17', 'Importada do Flashscore (id EZO1QsbK)'),
    ('UD Alagoana W', 'Milena Costa', 'Meia', date '1997-03-14', 'Importada do Flashscore (id 2oQ58FSk)'),
    ('UD Alagoana W', 'Thayane da Silva Costa', '', null, 'Importada do Flashscore (id Wxp9guHa)'),
    ('União-RN W', 'Aninha', 'Atacante', date '2001-06-26', 'Importada do Flashscore (id lv44n118)'),
    ('União-RN W', 'Dany', 'Defensor', date '1993-08-07', 'Importada do Flashscore (id MgNu16Dr)'),
    ('União-RN W', 'Gabi', 'Meia', date '1996-12-26', 'Importada do Flashscore (id IeyqvzSi)'),
    ('União-RN W', 'Gi', 'Meia', date '1992-09-02', 'Importada do Flashscore (id 48FL3M1I)'),
    ('União-RN W', 'Leticia Xing', 'Meia', date '2003-10-13', 'Importada do Flashscore (id 2cABGTCk)'),
    ('União-RN W', 'Maria Santana', 'Meia', date '2003-03-17', 'Importada do Flashscore (id 6ksU4HcS)'),
    ('União-RN W', 'Mariana da Silva', 'Meia', date '2003-09-16', 'Importada do Flashscore (id O6N0aeLk)'),
    ('União-RN W', 'Mayara Shakira', 'Defensor', date '2003-03-06', 'Importada do Flashscore (id IVykDf6c)'),
    ('União-RN W', 'Priscila Silva', 'Atacante', date '1998-06-25', 'Importada do Flashscore (id 2mqLXHtP)'),
    ('Vasco W', 'Carolzinha', 'Atacante', date '1997-09-22', 'Importada do Flashscore (id 8pICTizp)'),
    ('Vasco W', 'Fernanda Tandeski', 'Defensor', date '1996-03-05', 'Importada do Flashscore (id 27JpICw8)'),
    ('Vasco W', 'Heloisa Kuhn', 'Atacante', date '2008-05-06', 'Importada do Flashscore (id SKeAo8kd)'),
    ('Vasco W', 'Juliana Santos', 'Meia', date '1995-04-24', 'Importada do Flashscore (id UyCwIDqB)'),
    ('Vasco W', 'Larissa', 'Atacante', date '2002-06-21', 'Importada do Flashscore (id rDsEGSRD)'),
    ('Vasco W', 'Lidy', 'Meia', date '1995-04-03', 'Importada do Flashscore (id UguSClG5)'),
    ('Vasco W', 'Lourdes Oliveira', 'Meia', date '1999-07-16', 'Importada do Flashscore (id S2DIbtni)'),
    ('Vasco W', 'Nath Branco', 'Defensor', date '1998-03-04', 'Importada do Flashscore (id AFsJyxI1)'),
    ('Vasco W', 'Nayara Couto', 'Meia', date '2002-05-07', 'Importada do Flashscore (id 0Kxib9rJ)'),
    ('Vasco W', 'Rayane', 'Defensor', date '1999-07-08', 'Importada do Flashscore (id 0zRwS3Kp)'),
    ('Vasco W', 'Silmara', 'Atacante', date '2003-07-25', 'Importada do Flashscore (id SUWnhBuN)'),
    ('Vasco W', 'Tefa', 'Meia', date '2003-03-21', 'Importada do Flashscore (id OKONrbOj)'),
    ('Vasco W', 'Vanessa Arce Fretes', 'Defensor', date '2000-05-27', 'Importada do Flashscore (id bofVZsi0)'),
    ('Vasco W', 'Vick', 'Atacante', date '2004-03-12', 'Importada do Flashscore (id OSYfx0P8)'),
    ('Vasco W', 'Vilmara', 'Defensor', date '1998-06-09', 'Importada do Flashscore (id xOYTQO8t)'),
    ('Vila Nova W', 'Aissa', 'Atacante', date '2004-11-26', 'Importada do Flashscore (id CjdepCmC)'),
    ('Vila Nova W', 'Amanda Gomes', '', date '1997-10-20', 'Importada do Flashscore (id xljlzfxc)'),
    ('Vila Nova W', 'Bianca', 'Defensor', date '2003-10-20', 'Importada do Flashscore (id ANHaBzzf)'),
    ('Vila Nova W', 'Jessica Rodrigues Meira', 'Defensor', date '2000-08-01', 'Importada do Flashscore (id CdPPVpxH)'),
    ('Vila Nova W', 'Thalita Evelyn', 'Meia', date '2008-02-16', 'Importada do Flashscore (id tUENqOqK)'),
    ('Vila Nova W', 'Thaynara', 'Atacante', date '2000-07-02', 'Importada do Flashscore (id UoZPFsD3)'),
    ('Várzea Grande W', 'Tania Maranhao', 'Defensor', date '1974-10-03', 'Importada do Flashscore (id nXxexB6e)'),
    ('Ypiranga-AP W', 'Beatriz Ferreira', '', null, 'Importada do Flashscore (id vclRJ1AE)'),
    ('Ypiranga-AP W', 'Karla Fayze Oliveira Marques', '', null, 'Importada do Flashscore (id 4KewvnM0)'),
    ('Ypiranga-AP W', 'Karoline Almeida', 'Defensor', date '2004-04-22', 'Importada do Flashscore (id 0xMwp2b4)'),
    ('Ypiranga-AP W', 'Makolly', '', date '1996-05-19', 'Importada do Flashscore (id niH1hbFc)'),
    ('Ypiranga-AP W', 'Nenem', '', null, 'Importada do Flashscore (id CMGboUTQ)'),
    ('Ypiranga-AP W', 'Paula', 'Meia', date '2005-02-18', 'Importada do Flashscore (id jH3eV1hc)'),
    ('Ypiranga-AP W', 'Thayna Conceição', 'Meia', date '2005-03-01', 'Importada do Flashscore (id fPjwnOTi)')
) as v(time_nome, nome, posicao, nasc, obs)
left join lateral (select id from times where nome = v.time_nome order by id limit 1) t on true;

do $$
declare faltando text;
begin
    select string_agg(distinct time_nome, ', ') into faltando from fs_jogadora where timeid is null;
    if faltando is not null then
        raise exception 'Time(s) não encontrados - rode antes copa-do-brasil-feminina-2026-flashscore.sql: %', faltando;
    end if;
end $$;

-- Nome comparável: sem acento, minúsculo, só letras e espaço.
create function pg_temp.fs_norm(t text) returns text language sql immutable as $f$
    select trim(regexp_replace(lower(translate(coalesce(t, ''),
        'áàâãäéèêëíìîïóòôõöúùûüçñÁÀÂÃÄÉÈÊËÍÌÎÏÓÒÔÕÖÚÙÛÜÇÑ',
        'aaaaaeeeeiiiiooooouuuucnaaaaaeeeeiiiiooooouuuucn')), '[^a-z ]+', ' ', 'g'))
$f$;

-- Mesmo nome "parecido": igual, muito semelhante (pg_trgm) ou um contido no outro
-- palavra por palavra ("Lodi" x "Andressa Lodi").
create function pg_temp.fs_parecido(a text, b text) returns boolean language sql immutable as $f$
    select pg_temp.fs_norm(a) = pg_temp.fs_norm(b)
        or similarity(pg_temp.fs_norm(a), pg_temp.fs_norm(b)) >= 0.6
        or string_to_array(pg_temp.fs_norm(a), ' ') <@ string_to_array(pg_temp.fs_norm(b), ' ')
        or string_to_array(pg_temp.fs_norm(b), ' ') <@ string_to_array(pg_temp.fs_norm(a), ' ')
$f$;

-- Quem já existe não é importada de novo:
--   1. mesmo id do Flashscore (em qualquer time);
--   2. mesmo time e nome parecido (elenco que já existia, de outra fonte);
--   3. outro time, mesmo nome e mesma data de nascimento (a mesma pessoa em outro clube).
create temp table fs_existente on commit drop as
select distinct on (c.obs) c.obs, f.time_nome, f.nome as nome_flashscore, j.id as jogador_id, j.nome as nome_base,
       tj.nome as time_base, c.motivo
from (
    select f.obs, j.id, 1 as prioridade, 'mesmo id do Flashscore' as motivo
    from fs_jogadora f join jogadores j on j.observacoes = f.obs
    union all
    select f.obs, j.id, 2, 'nome parecido no mesmo time'
    from fs_jogadora f join jogadores j on j.timeid = f.timeid
    where pg_temp.fs_parecido(j.nome, f.nome)
    union all
    select f.obs, j.id, 3, 'mesmo nome e nascimento em outro time'
    from fs_jogadora f join jogadores j on j.datanascimento::date = f.nasc
    where pg_temp.fs_norm(j.nome) = pg_temp.fs_norm(f.nome)
) c
join fs_jogadora f on f.obs = c.obs
join jogadores j on j.id = c.id
join times tj on tj.id = j.timeid
order by c.obs, c.prioridade, j.id;

insert into jogadores (nome, posicao, datanascimento, timeid, observacoes, atualizado, aposentado, dtinc, dtalt)
select f.nome, f.posicao, f.nasc, f.timeid, f.obs, false, false, now(), now()
from fs_jogadora f
where not exists (select 1 from fs_existente e where e.obs = f.obs);

-- Relatório: quem ficou de fora por já existir (a não ser pelo próprio id, que é
-- só o script rodando de novo).
select time_nome as time_copa, nome_flashscore, nome_base, time_base, jogador_id, motivo
from fs_existente
where motivo <> 'mesmo id do Flashscore'
order by time_copa, nome_flashscore;

-- Conferência
select count(*) as jogadoras_flashscore_nos_times_da_copa
from jogadores j join fs_jogadora f on f.obs = j.observacoes;

commit;
