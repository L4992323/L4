# Abrir os apps só pelo launcher

O launcher já faz a parte dele:
- `BlackHole.exe --abrir=<id>` traz o launcher para a frente **na aba do app**, onde fica o botão ABRIR. Ele não abre o app sozinho.
  Se o launcher já estiver aberto, a janela aberta recebe o pedido.
- Ele grava o próprio caminho em `HKCU\Software\BLACK HOLE\Launcher`, valor `Path`.
- Logo antes de abrir um app pelo botão ABRIR, ele grava um **passe** em `HKCU\Software\BLACK HOLE\Launcher`:
  valor `Abrir_<ID>` (texto) com a hora UTC em ticks do .NET (`DateTime.UtcNow.Ticks`).
- Ele cria atalhos no Menu Iniciar em `BLACK HOLE\<app>`, que também passam pelo launcher.

Falta cada app recusar abrir sem o passe.
Cole o texto abaixo no chat de cada app, trocando `<ID>` pelo id certo:
- HIDRA Optimizer: `otimizador`
- HIDRA CORE: `core`
- HIDRA Ant Cheater: `anticheat`

---

Regra nova do dono (13 Dez): o app **só abre pelo launcher BLACK HOLE**. Abrir pelo atalho, pela barra de tarefas ou pelo .exe leva a pessoa para a aba do app no launcher, onde ela clica em ABRIR.

1. **Na hora de abrir:**
   - Leia `HKCU\Software\BLACK HOLE\Launcher`, valor `Abrir_<ID>`.
   - Se existir e a hora gravada for de **menos de 30 segundos atrás** (`DateTime.UtcNow.Ticks - valor < 30 s`): apague esse valor e abra normal.
   - Se não existir ou estiver velho: leia o valor `Path` da mesma chave; se o arquivo existir, rode `"<Path>" --abrir=<ID>` e feche o app na hora, sem mostrar janela.
   - Ainda abrindo como administrador, o app enxerga essa chave do mesmo usuário (HKCU).
2. **Não desviar** (abrir normal, sem passe) quando:
   - o launcher não está instalado (a chave ou o arquivo de `Path` não existe), para ninguém ficar travado;
   - o app foi aberto pelo Windows ao ligar o PC, por uma tarefa agendada, pela bandeja ou depois de se atualizar sozinho;
   - for instalação ou desinstalação (ex.: `--install`, `--uninstall`, `--quiet`);
   - já existe outra cópia do app aberta (só traga a janela dela para a frente).
3. **Barra de tarefas:** se o seu framework permitir, faça a janela principal usar a propriedade `System.AppUserModel.RelaunchCommand = "<Path>" --abrir=<ID>`, com `RelaunchDisplayNameResource` e `RelaunchIconResource`. Assim, quem fixa o app com ele aberto fixa o caminho pelo launcher.
4. **Não mudar** o login, a licença nem as permissões de administrador que já existem. Teste: abrir pelo .exe (deve ir para o launcher), pelo botão ABRIR do launcher (deve abrir), e sem o launcher instalado (deve abrir normal).
