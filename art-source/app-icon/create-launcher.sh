#!/usr/bin/env sh
set -eu
app_dir=$(CDPATH= cd -- "$(dirname -- "$0")" && pwd)
case "$app_dir" in *'"'*|*'`'*|*'\'*|*'$'*) printf '%s\n' 'Unsupported quote or escape in launcher path.' >&2; exit 1;; esac
cat > "$app_dir/VectorLogistics.desktop" <<EOF
[Desktop Entry]
Type=Application
Version=1.0
Name=Vector Logistics
Comment=Industrial logistics strategy
Exec="$app_dir/launch.sh"
Path=$app_dir
Icon=$app_dir/VectorLogistics.png
Terminal=false
Categories=Game;StrategyGame;
StartupWMClass=Vector Logistics
EOF
chmod +x "$app_dir/VectorLogistics.desktop"
printf '%s\n' "$app_dir/VectorLogistics.desktop"
