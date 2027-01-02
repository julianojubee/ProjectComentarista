# Atualizador do Transfermarkt

Roda nesta máquina, porque a busca a partir do servidor de produção falha. Lê times e
jogadores do banco (conexão só de leitura), busca os elencos no Transfermarkt e gera,
em `saida-transfermarkt/` (fora do git):

- `.csv`: relatório para conferir (casados, só no site, só no Transfermarkt, times não processados);
- `.sql`: script para rodar em produção. Transação única; pula quem mudou de time depois da geração.

Time sem **Link do Transfermarkt** no cadastro: o programa procura o clube (na página
da liga) e só aceita se pelo menos 3 jogadores tiverem a mesma data de
nascimento. O link achado vai no mesmo script. As ligas com página conhecida estão em
`LigasTransfermarkt.cs`.

## Configurar (uma vez)

Os valores ficam em user-secrets, fora do projeto. A porta da conexão é a porta local do túnel.

```powershell
dotnet user-secrets set "Producao:Ssh" "usuario@servidor" --project AtualizadorTransfermarkt
dotnet user-secrets set "Producao:Conexao" "Host=127.0.0.1;Port=55432;Database=projectcomentarista;Username=USUARIO;Password=SENHA" --project AtualizadorTransfermarkt
```

Sem `Producao:Ssh`, conecta direto no endereço da conexão (túnel aberto à parte).

## Usar

```powershell
dotnet build AtualizadorTransfermarkt -c Release
AtualizadorTransfermarkt\bin\Release\net9.0\AtualizadorTransfermarkt.exe
```

Abre a tela em http://localhost:5178 (só este computador acessa). Deixe a janela preta
aberta enquanto usa.

O banco precisa estar com o site na mesma versão: depois de atualizar o programa, faça o
deploy do site primeiro.

1. Escolha a liga (competições de clubes do site, na temporada mais recente).
2. Marque os times ou busque todos. Os sem link são procurados na hora.
   "Buscar todos" pula os times atualizados nos últimos 3 dias; para incluir, marque-os.
3. Confira os jogadores. Possíveis cadastros duplicados já vêm desmarcados.
   Quem só tem o nome abreviado ("F. Abadía") ganha o nome completo; o nome curto do
   campinho não muda.
   A posição principal ("Volante", "Ponta Direita") também é gravada, para a nota por função.
   A posição que aparece nas telas do site não muda.
   As fotos do site e do Transfermarkt aparecem lado a lado. "Usar esta foto" já vem marcado
   para quem está sem foto ou com a silhueta genérica da api-football.
4. Gere o script e clique em **Executar em produção**. Só aí o site muda. Se preferir, copie
   o comando e rode no PowerShell.

O botão roda o script no servidor pelo SSH, com o mesmo acesso do comando. Antes de gravar,
salva um `...-desfazer.sql` com os valores anteriores; para voltar atrás, rode esse arquivo
com o comando que a tela mostra. Ele não mexe em quem mudou de time ou de id depois.

Se o Transfermarkt recusar (403) ou pedir verificação humana (405), a busca para. Espere algumas horas.
Para não chegar nisso, o programa faz uma consulta a cada 10 segundos e guarda cada página
de elenco por 3 dias em `saida-transfermarkt/paginas/`. "Baixar de novo" ignora as guardadas.

**Com a consulta bloqueada:** na tela dos times, abra "Use páginas salvas do navegador". Marque
os times, abra o elenco pelos links, salve cada página (Ctrl+S, somente HTML) e escolha os
arquivos. Daí em diante é igual: conferir, gerar e executar.

Time sem link também serve: abra no Transfermarkt o elenco do clube na visão detalhada e salve.
O programa reconhece o time da liga pelas datas de nascimento (pelo menos 3 iguais) e põe o
link no mesmo script.

## Transferências

Na aba **Transferências**, escolha a liga. Uma consulta traz as entradas e saídas de todos os
clubes dela, e o programa compara com o time de cada jogador no site. Copa não tem essa página.

- **Confirmadas** (já marcadas): o elenco do clube novo no Transfermarkt tem o jogador.
- **Para conferir** (desmarcadas): a página diz que mudou, mas nenhum elenco confirma.
- As outras abas são só para consulta: sem clube, clube sem link no site, não achados e já certas.

O script troca o time, grava o contrato novo e registra na Janela de Transferências. Quem ainda
não tem contrato conhecido fica sem, até a próxima busca de contratos do time. Para desfazer,
vale o mesmo `...-desfazer.sql`. Quando o jogador estrear, a importação não registra de novo.

A página da liga fica guardada por um dia. Dos elencos, só são consultados os que decidem algum
caso, e o guardado é baixado de novo quando é de antes da mudança. Com a consulta bloqueada, a
página da liga também pode ser salva pelo navegador.

Depois de gravar transferências, rode a busca de contratos dos times que mudaram, se quiser os
outros dados (foto, nome completo, altura).

O programa não usa o histórico de transferências de cada jogador nem a busca por nome do Transfermarkt: o
`robots.txt` de lá não permite esses endereços (`/ceapi` e `/schnellsuche`).

Sem tela: `--competicao 1,90` ou `--time 344`. `--local` usa o banco de desenvolvimento e
`--ajuda` mostra tudo.

Os ids do banco local são diferentes dos de produção: script gerado com `--local`
(arquivo `transfermarkt-local-...`) nunca deve ser rodado em produção.

O visual vem do `site.css` e das fontes do `ControleFutebolWeb`, copiados no build; o que é
só desta tela fica em `tela/`.
