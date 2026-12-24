#!/usr/bin/env bash
# Instala (ou atualiza) o LTail para o usuário atual: um executável autocontido, de arquivo único, em
# ~/.local/opt/LTail, o comando "ltail" em ~/.local/bin e o atalho no menu. Nada precisa de root.
#
# Uso:
#   ./publicar.sh                              # compila daqui e instala (ou atualiza)
#   ./publicar.sh -d /tmp/ltail --sem-atalho   # uma cópia de teste: o instalado e o menu ficam como estão
#
# O LTail aberto continua com a versão antiga até fechar.
set -euo pipefail

raiz="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
destino="$HOME/.local/opt/LTail"
atalho=1
while [ $# -gt 0 ]; do
    case "$1" in
        -d|--destino) destino="${2:?falta a pasta depois de $1}"; shift 2 ;;
        --sem-atalho) atalho=0; shift ;;
        -h|--help) sed -n '2,9p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) echo "opção desconhecida: $1" >&2; exit 2 ;;
    esac
done

case "$(uname -m)" in
    x86_64) rid=linux-x64 ;;
    aarch64|arm64) rid=linux-arm64 ;;
    *) echo "arquitetura não suportada: $(uname -m)" >&2; exit 1 ;;
esac
command -v dotnet >/dev/null || { echo "Falta o .NET SDK 10 (no Fedora: sudo dnf install dotnet-sdk-10.0)." >&2; exit 1; }

# monta numa pasta temporária e só troca no fim: falha no meio não deixa a instalação pela metade
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT
dotnet publish "$raiz/src/LTail/LTail.csproj" -r "$rid" -c Release --self-contained true \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none -o "$tmp" -nologo -v quiet

mkdir -p "$destino"
cp "$tmp/LTail" "$destino/.LTail.novo"
chmod 755 "$destino/.LTail.novo"
mv -f "$destino/.LTail.novo" "$destino/LTail"
printf '  %s  %s  %s\n' "$destino/LTail" "$(du -h "$destino/LTail" | cut -f1)" "$("$destino/LTail" --version)"
[ "$atalho" = 1 ] || exit 0

dados="${XDG_DATA_HOME:-$HOME/.local/share}"
mkdir -p "$HOME/.local/bin" "$dados/applications" "$dados/icons/hicolor/256x256/apps" "$dados/icons/hicolor/scalable/apps"
ln -sfn "$destino/LTail" "$HOME/.local/bin/ltail"
cp "$raiz/src/LTail/Assets/ltail.png" "$dados/icons/hicolor/256x256/apps/ltail.png"
cp "$raiz/src/LTail/Assets/ltail.svg" "$dados/icons/hicolor/scalable/apps/ltail.svg"
cat > "$dados/applications/ltail.desktop" <<EOF
[Desktop Entry]
Type=Application
Name=LTail
GenericName=Tailscale
Comment=Gerencia o Tailscale deste computador
Exec="$destino/LTail"
Icon=ltail
Terminal=false
Categories=Network;
Keywords=tailscale;vpn;rede;wireguard;taildrop;
StartupWMClass=LTail
StartupNotify=false
EOF
command -v update-desktop-database >/dev/null && update-desktop-database "$dados/applications" || true
command -v gtk-update-icon-cache >/dev/null && gtk-update-icon-cache -q -t -f "$dados/icons/hicolor" || true
echo "  atalho: $dados/applications/ltail.desktop e o comando $HOME/.local/bin/ltail"
