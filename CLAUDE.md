# CLAUDE.md

## O que é

LTail: a janela do Tailscale deste computador, só Linux. C# / .NET 10 / Avalonia 11.3 / CommunityToolkit.Mvvm. Fale
com o usuário em português do Brasil; o código também é em português, como nos outros projetos dele.

## Comandos

```bash
dotnet test                              # xUnit + Avalonia.Headless; nada abre na tela
LTAIL_FOTOS=/tmp/fotos dotnet test       # grava as fotos das telas, para conferir o visual
./publicar.sh                            # compila e instala
```

Contra um tailscaled de verdade, **nunca o do sistema** (os testes mudam as preferências): um isolado, sem root nem conta.

```bash
D=$(mktemp -d)
tailscaled --tun=userspace-networking --statedir=$D --socket=$D/s.sock --port=0 --no-logs-no-support &
LTAIL_SOCKET_DE_TESTE=$D/s.sock dotnet test --filter DeVerdadeTests   # exige o estado zerado a cada vez
LTAIL_SOCKET=$D/s.sock LTAIL_HOME=$D dotnet run --project src/LTail   # o app nele (abre janela: avise antes)
```

## Estrutura

- `Tailscale/` — `Servico` (LocalAPI no socket para ler, o comando `tailscale` para mudar), `Modelos` (só os campos
  usados), `Formatos` (textos).
- `ViewModels/` — `JanelaViewModel`, uma parte por tela; `DispositivoVm`, `PreferenciaVm`, `Dialogo`. O que é da área de
  trabalho passa por `IAmbiente`.
- `Views/` — uma `UserControl` por seção. `JanelaDoLinux` é cópia da do GRepos e `BotoesDoGnome` da do LTerm: correção
  feita num vale para os outros. `Styles/Theme.axaml` veio do GTerm.
- `Controls/Glifos.cs` — os ícones; o desenho sai de `ferramentas/glifos/gerar.py`.

## Regras e armadilhas

- **Mudar exige o "operator".** Sem ele o tailscaled responde "access denied"; `MudarAsync` oferece autorizar (pkexec) e
  tenta de novo. Ele é guardado **por conta** do Tailscale: outra conta pede de novo (o `login` já leva `--operator`).
- **Entrar não é pelo `tailscale up`.** Com qualquer preferência fora do padrão (um `--hostname`) e sem conta, ele recusa
  e manda repetir todas as opções. O Entrar usa a LocalAPI (`PATCH prefs` + `login-interactive`), como os apps oficiais.
- **Consulta atrasada.** A que começou antes de um comando traz o estado velho e desfaria a chave na tela: `_geracao` a
  descarta.
- **As listas só mudam quando mudam** (`Igualar`): refazer a cada consulta fecharia o menu aberto num item.
- **O endereço do login e o usuário do SSH** são conferidos antes de ir para o xdg-open e para a linha do ssh.
- **Seletor de tipo no AXAML não pega subclasse**: `ComIcone` precisa do `StyleKeyOverride`.
- Git em `/mnt/3C0CEC910CEC478A` (NTFS) precisa de `safe.directory` e `core.filemode=false`. Nunca commitar sem pedido.
