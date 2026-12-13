# Abrir os apps pelo launcher (igual ao Riot Client)

O launcher já faz a parte dele:
- `BlackHole.exe --abrir=<id>` mostra o launcher, vai na aba do app e abre o app.
  Se o launcher já estiver aberto, a janela aberta recebe o pedido.
- Ele grava o próprio caminho em `HKCU\Software\BLACK HOLE\Launcher`, valor `Path`.
- Ele cria atalhos no Menu Iniciar em `BLACK HOLE\<app>`, que também passam pelo launcher.

Falta cada app desviar para o launcher quando a pessoa abre o app direto, pela barra de tarefas ou por um atalho antigo.
Cole o texto abaixo no chat de cada app, trocando `<ID>` pelo id certo:
- HIDRA Optimizer: `otimizador`
- HIDRA CORE: `core`
- HIDRA Ant Cheater: `anticheat`

---

Regra nova do dono (13 Dez): o app só abre passando pelo launcher BLACK HOLE, como os jogos da Riot passam pelo Riot Client.

1. **Na hora de abrir:**
   - Leia `HKCU\Software\BLACK HOLE\Launcher`, valor `Path`.
   - Se o arquivo existir e **não houver nenhum processo `BlackHole` rodando**, rode `"<Path>" --abrir=<ID>` e feche o app na hora, sem mostrar janela.
   - O launcher abre o app em seguida. Nessa segunda vez o `BlackHole` já está rodando, então o app abre normal.
2. **Não desviar** quando:
   - o launcher não está instalado (a chave ou o arquivo não existe): abra normal, para ninguém ficar travado;
   - o app foi aberto pelo Windows ao ligar o PC, por uma tarefa agendada, pela bandeja ou depois de se atualizar sozinho;
   - for instalação ou desinstalação (ex.: `--install`, `--uninstall`, `--quiet`).
3. **Barra de tarefas:** se o seu framework permitir, faça a janela principal usar a propriedade `System.AppUserModel.RelaunchCommand = "<Path>" --abrir=<ID>`, com `RelaunchDisplayNameResource` e `RelaunchIconResource`. Assim, quem fixa o app com ele aberto fixa o caminho pelo launcher.
4. **Não mudar** o login, a licença nem as permissões de administrador que já existem. Teste com o launcher fechado e com ele aberto.
