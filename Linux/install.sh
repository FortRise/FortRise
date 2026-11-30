#!/usr/bin/env bash
set -euo pipefail

SRC="$(cd "$(dirname "$0")" && pwd)"
DEFAULT_DIR="$HOME/.local/share/Steam/steamapps/common/TowerFall"
USER_SHARE="${XDG_DATA_HOME:-$HOME/.local/share}"
SYSTEM_SHARE="/usr/share"
ICON_SIZES=(16x16 32x32 48x48 64x64 128x128 256x256 512x512)

usage() {
    echo "Usage: $0 [install|uninstall] [TowerFall directory]"
}

refresh_caches() {
    local share="$1" sudo="$2"
    command -v update-desktop-database >/dev/null && $sudo update-desktop-database "$share/applications" || true
    command -v gtk-update-icon-cache >/dev/null && $sudo gtk-update-icon-cache -qtf "$share/icons/hicolor" || true
}

install_fortrise() {
    local game_dir="$1"
    if [ -z "$game_dir" ]; then
        read -rp "TowerFall directory [$DEFAULT_DIR]: " game_dir
        game_dir="${game_dir:-$DEFAULT_DIR}"
    fi
    game_dir="${game_dir/#\~/$HOME}"
    game_dir="${game_dir%/}"

    if [ ! -f "$game_dir/TowerFall.exe" ]; then
        echo "TowerFall.exe was not found in '$game_dir'." >&2
        exit 1
    fi

    local share sudo scope
    echo "Install the desktop entry for:"
    echo "  1) Current user ($USER_SHARE)"
    echo "  2) All users ($SYSTEM_SHARE, requires sudo)"
    read -rp "Choice [1]: " scope
    case "${scope:-1}" in
        1) share="$USER_SHARE"; sudo="" ;;
        2) share="$SYSTEM_SHARE"; sudo="sudo" ;;
        *) echo "Invalid choice." >&2; exit 1 ;;
    esac

    echo "Copying FortRise to '$game_dir/FortRise'"
    cp -a "$SRC/FortRise" "$game_dir/"
    chmod +x "$game_dir/FortRise/FortRise"

    local install_dir="$game_dir/FortRise"
    local exec_path path_value
    exec_path=$(printf '%s' "$install_dir/FortRise" | sed -e 's/[\\"`$]/\\&/g' -e 's/\\/\\\\/g' -e 's/%/%%/g')
    path_value=$(printf '%s' "$install_dir" | sed -e 's/\\/\\\\/g')

    desktop_tmp="$(mktemp)"
    trap 'rm -f "$desktop_tmp"' EXIT
    while IFS= read -r line || [ -n "$line" ]; do
        case "$line" in
            Exec=@EXEC@) printf 'Exec="%s"\n' "$exec_path" ;;
            Path=@PATH@) printf 'Path=%s\n' "$path_value" ;;
            *) printf '%s\n' "$line" ;;
        esac
    done < "$SRC/usr/share/applications/FortRise.desktop" > "$desktop_tmp"

    echo "Installing desktop entry and icons to '$share'"
    $sudo install -Dm644 "$desktop_tmp" "$share/applications/FortRise.desktop"
    for icon in "$SRC"/usr/share/icons/hicolor/*/apps/FortRise.png; do
        local size
        size="$(basename "$(dirname "$(dirname "$icon")")")"
        $sudo install -Dm644 "$icon" "$share/icons/hicolor/$size/apps/FortRise.png"
    done

    refresh_caches "$share" "$sudo"
    echo "FortRise has been installed."
}

uninstall_fortrise() {
    local game_dir="$1" found_dir="" removed=0

    for share in "$USER_SHARE" "$SYSTEM_SHARE"; do
        local desktop="$share/applications/FortRise.desktop" sudo="" changed=0
        [ "$share" = "$SYSTEM_SHARE" ] && sudo="sudo"

        if [ -f "$desktop" ]; then
            if [ -z "$found_dir" ]; then
                found_dir=$(sed -n 's/^Path=//p' "$desktop" | head -n1 | sed -e 's/\\\\/\\/g')
            fi
            echo "Removing desktop entry from '$share'"
            $sudo rm -f "$desktop"
            changed=1
        fi

        for size in "${ICON_SIZES[@]}"; do
            local icon="$share/icons/hicolor/$size/apps/FortRise.png"
            if [ -f "$icon" ]; then
                $sudo rm -f "$icon"
                changed=1
            fi
        done

        if [ "$changed" -eq 1 ]; then
            removed=1
            refresh_caches "$share" "$sudo"
        fi
    done

    local install_dir=""
    if [ -n "$game_dir" ]; then
        game_dir="${game_dir/#\~/$HOME}"
        install_dir="${game_dir%/}/FortRise"
    elif [ -n "$found_dir" ]; then
        install_dir="$found_dir"
    fi

    if [ -n "$install_dir" ] && [ -f "$install_dir/FortRise" ]; then
        echo "FortRise is installed in '$install_dir'."
        echo "WARNING: this folder also contains your installed mods (Mods) and mod saves (Saves)."
        local answer
        read -rp "Delete this folder? [y/N]: " answer
        case "$answer" in
            y|Y|yes|YES)
                rm -rf "$install_dir"
                echo "Removed '$install_dir'."
                removed=1
                ;;
            *)
                echo "Kept '$install_dir'."
                ;;
        esac
    elif [ -n "$install_dir" ]; then
        echo "No FortRise installation found in '$install_dir'."
    fi

    if [ "$removed" -eq 1 ]; then
        echo "FortRise has been uninstalled."
    else
        echo "Nothing to uninstall."
    fi
}

action="${1:-}"
case "$action" in
    install) install_fortrise "${2:-}" ;;
    uninstall|--uninstall|-u) uninstall_fortrise "${2:-}" ;;
    -h|--help) usage ;;
    "")
        echo "  1) Install"
        echo "  2) Uninstall"
        read -rp "Choice [1]: " choice
        case "${choice:-1}" in
            1) install_fortrise "" ;;
            2) uninstall_fortrise "" ;;
            *) echo "Invalid choice." >&2; exit 1 ;;
        esac
        ;;
    *) install_fortrise "$action" ;;
esac
