# LTail

Gerencia o Tailscale deste computador (Linux), no visual do GTerm, do GRepos e do LTerm. C# / .NET 10 / Avalonia 11.3.

- **Dispositivos**: quem está online, por conexão direta ou relay; copiar IP e nome, SSH (abre no LTerm), ping, enviar arquivos.
- **Nó de saída**: escolher por onde sai a internet, ou oferecer este computador.
- **Arquivos**: enviar e receber pelo Taildrop.
- **Diagnóstico**: avisos do Tailscale, UDP/IPv6/NAT e os relays mais próximos.
- **Preferências**: DNS, rotas, bloqueio de entrada, SSH, atualização, nome, redes anunciadas e o tema.
- **Conta**: entrar, trocar, sair.

## Instalar

```bash
./publicar.sh --release    # a última versão do GitHub, sem compilar
./publicar.sh              # compila daqui (precisa do .NET SDK 10)
```

Os dois põem o LTail em `~/.local/opt/LTail`, com o comando `ltail` e o atalho no menu. Precisa do Tailscale instalado.

Uma vez por dia o LTail procura versão nova e avisa na lateral; o clique instala. Dá para desligar em Preferências.

## Permissão

Ver não pede nada. Para mudar, o Tailscale exige root ou o usuário "operator". Na primeira mudança o LTail oferece
autorizar o seu (`tailscale set --operator=<usuário>`), com a senha pedida pelo sistema; depois disso, nunca mais. O
"operator" vale também para o comando `tailscale` no terminal. Para desfazer: `sudo tailscale set --operator=`.

Atalhos: Ctrl+F filtra, F5 atualiza.

## Licença

[GPL-3.0](LICENSE). Os ícones da fonte `LTail Glifos` são da Fluent UI System Icons (MIT, licença em
`src/LTail/Assets/Fontes`).
