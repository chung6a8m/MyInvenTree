#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
CHECKOUT="${UPSTREAM_DIR:-.upstream/inventree}"
if [[ "$CHECKOUT" != /* ]]; then CHECKOUT="$ROOT/$CHECKOUT"; fi
UPSTREAM_DIR="$CHECKOUT" bash "$ROOT/scripts/verify-upstream.sh"
[[ -z "$(git -C "$CHECKOUT" status --porcelain)" ]] || {
  echo 'The pinned checkout must be clean.' >&2
  exit 1
}
PIN=0a803ef22a736a479439a73d4776ed26abb59924
SOURCE=src/backend/InvenTree/InvenTree/static/tabler-icons
DEST="$ROOT/src/MyInvenTree.Api/CompatibilityAssets/tabler-icons"
mkdir -p "$(dirname "$DEST")"
STAGE="$(mktemp -d "$(dirname "$DEST")/.task8-icons.XXXXXX")"
trap 'rm -rf -- "$STAGE"' EXIT
while read -r hash file; do
  [[ "$(git -C "$CHECKOUT" rev-parse "$PIN:$SOURCE/$file")" == "$hash" ]]
  git -C "$CHECKOUT" cat-file blob "$hash" > "$STAGE/$file"
  [[ "$(git -C "$CHECKOUT" hash-object "$STAGE/$file")" == "$hash" ]]
done <<'ASSETS'
0f52ecfafc91e6a4cca87a671c94b61f717d62a0 icons.json
a70119c01b7f3b2f322f1ff4bc530bb0df57342c tabler-icons.woff2
e9a04839d55b60e15eccbe93dd40020310165c94 tabler-icons.woff
24ccd00e9e73f18ccd9b7ffd1b95b92fe8d07d89 tabler-icons.ttf
974db1ac4bf441b79b9d7004206ce934f934d5e0 LICENSE
ASSETS
mkdir -p "$DEST"
for file in icons.json tabler-icons.woff2 tabler-icons.woff tabler-icons.ttf LICENSE; do
  mv -- "$STAGE/$file" "$DEST/$file"
done
echo "Verified and prepared pinned Tabler Icons assets."
