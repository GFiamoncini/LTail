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
./publicar.sh    # ~/.local/opt/LTail, o comando ltail e o atalho no menu
```

Precisa do Tailscale instalado e, para compilar, do .NET SDK 10.

## Permissão

Ver não pede nada. Para mudar, o Tailscale exige root ou o usuário "operator". Na primeira mudança o LTail oferece
autorizar o seu (`tailscale set --operator=<usuário>`), com a senha pedida pelo sistema; depois disso, nunca mais. O
"operator" vale também para o comando `tailscale` no terminal. Para desfazer: `sudo tailscale set --operator=`.

Atalhos: Ctrl+F filtra, F5 atualiza.
