#!/usr/bin/env bash
# Instala (ou atualiza) o LTail para o usuário atual: um executável autocontido, de arquivo único, em
# ~/.local/opt/LTail, o comando "ltail" em ~/.local/bin e o atalho no menu. Nada precisa de root.
#
# Uso:
#   ./publicar.sh                              # compila daqui e instala (ou atualiza)
#   ./publicar.sh --release                    # baixa a última release do GitHub e instala, sem compilar
#   ./publicar.sh --arquivo LTail-1.0.0.N-linux-x64   # instala um executável já baixado
#   ./publicar.sh -d /tmp/ltail --sem-atalho   # uma cópia de teste: o instalado e o menu ficam como estão
#
# Compilando daqui, a versão sai das tags do git como no workflow (a última tag mais "dev.N"): assim o
# LTail instalado reconhece a próxima release e se atualiza sozinho. Fora de um clone, é "build local".
# O LTail aberto continua com a versão antiga até fechar.
set -euo pipefail

raiz="$(cd "$(dirname "$(readlink -f "$0")")" && pwd)"
destino="$HOME/.local/opt/LTail"
atalho=1
arquivo=""
release=0
while [ $# -gt 0 ]; do
    case "$1" in
        -d|--destino) destino="${2:?falta a pasta depois de $1}"; shift 2 ;;
        --sem-atalho) atalho=0; shift ;;
        --arquivo) arquivo="$(readlink -f "${2:?falta o arquivo depois de $1}")"; shift 2 ;;
        --release) release=1; shift ;;
        -h|--help) sed -n '2,15p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
        *) echo "opção desconhecida: $1" >&2; exit 2 ;;
    esac
done

case "$(uname -m)" in
    x86_64) rid=linux-x64 ;;
    aarch64|arm64) rid=linux-arm64 ;;
    *) echo "arquitetura não suportada: $(uname -m)" >&2; exit 1 ;;
esac

# monta numa pasta temporária e só troca no fim: falha no meio não deixa a instalação pela metade
tmp="$(mktemp -d)"
trap 'rm -rf "$tmp"' EXIT

if [ "$release" = 1 ]; then
    # a última release pela página, não pela API (como o app, em Servicos/Atualizador.cs): /releases/latest
    # redireciona para /releases/tag/<tag>, e o executável tem endereço fixo. A API sem login tem cota de 60/h
    # por IP, dividida com a rede toda; esgotada, o --release falhava
    repo=https://github.com/GFiamoncini/LTail
    pagina="$(curl -fsS -o /dev/null -w '%{redirect_url}' "$repo/releases/latest")" || pagina=""
    case "$pagina" in
        "$repo"/releases/tag/?*) tag="${pagina##*/releases/tag/}" ;;
        *) echo "Não achei a última release: $repo/releases/latest não levou a uma versão." >&2; exit 1 ;;
    esac
    url="$repo/releases/download/$tag/LTail-$tag-$rid"
    echo "  baixando $url"
    curl -fL --progress-bar -o "$tmp/LTail" "$url" || { echo "A release $tag não tem o executável para $rid." >&2; exit 1; }
elif [ -n "$arquivo" ]; then
    [ -f "$arquivo" ] || { echo "não achei $arquivo" >&2; exit 1; }
    cp "$arquivo" "$tmp/LTail"
else
    command -v dotnet >/dev/null || { echo "Falta o .NET SDK 10 (no Fedora: sudo dnf install dotnet-sdk-10.0)." >&2; exit 1; }
    # a versão das tags, como no workflow (.github/workflows/build.yml); sem git, build local
    carimbo=()
    git_() { git -C "$raiz" -c safe.directory='*' "$@"; }
    if git_ rev-parse --git-dir >/dev/null 2>&1; then
        if ultima="$(git_ describe --tags --abbrev=0 --match '[0-9]*.[0-9]*.[0-9]*.[0-9]*' 2>/dev/null)"; then
            prefixo="$ultima"; commits="$(git_ rev-list --count "$ultima..HEAD")"
        else
            prefixo=0.0.0.0; commits="$(git_ rev-list --count HEAD)"
        fi
        sufixo=""; [ "$commits" -gt 0 ] && sufixo="dev.$commits"
        carimbo=("-p:VersionPrefix=$prefixo" "-p:VersionSuffix=$sufixo")
    fi
    dotnet publish "$raiz/src/LTail/LTail.csproj" -r "$rid" -c Release --self-contained true \
        -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:DebugType=none "${carimbo[@]}" \
        -o "$tmp" -nologo -v quiet
fi
chmod 755 "$tmp/LTail"

mkdir -p "$destino"
# copia ao lado e troca com um mv: o LTail aberto continua com o executável antigo até fechar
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
