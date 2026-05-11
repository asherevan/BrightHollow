#!/bin/sh
printf '\033c\033]0;%s\a' BrightHollow
base_path="$(dirname "$(realpath "$0")")"
"$base_path/BrightHollow.x86_64" "$@"
