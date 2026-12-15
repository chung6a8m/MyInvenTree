#!/usr/bin/env bash
set -euo pipefail

ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
CHECKOUT="${UPSTREAM_DIR:-.upstream/inventree}"
if [[ "$CHECKOUT" != /* ]]; then CHECKOUT="$ROOT/$CHECKOUT"; fi
PIN=0a803ef22a736a479439a73d4776ed26abb59924
FRONTEND_TREE=c94a6ce1db7171d02a528c46d8d2eb9ad4222b9f
UPSTREAM_DIR="$CHECKOUT" bash "$ROOT/scripts/verify-upstream.sh" >&2
[[ -z "$(git -C "$CHECKOUT" status --porcelain)" ]] || {
  echo 'The pinned upstream checkout must be clean.' >&2
  exit 1
}
# Materialize the exact frontend Git subtree, including package.json,
# yarn.lock, translations, tests, public assets, and original LICENSE.
# Never copy a working tree, follow a moving ref, or install new versions.
ACTUAL_TREE="$(git -C "$CHECKOUT" rev-parse "$PIN:src/frontend")"
[[ "$ACTUAL_TREE" == "$FRONTEND_TREE" ]] || {
  echo 'Unexpected pinned frontend tree.' >&2
  exit 1
}
WORK="$(mktemp -d "$ROOT/src/MyInvenTree.Web/.generated.XXXXXX")"
trap 'rm -rf -- "$WORK"' ERR
mkdir -p "$WORK/src/frontend" "$WORK/images"
git -C "$CHECKOUT" archive "$PIN:src/frontend" | tar -x -C "$WORK/src/frontend"
git -C "$CHECKOUT" cat-file blob "$PIN:LICENSE" > "$WORK/LICENSE.upstream"
for image in inventree.png inventree_splash.jpg blank_image.png; do
  blob="$(git -C "$CHECKOUT" rev-parse "$PIN:src/backend/InvenTree/InvenTree/static/img/$image")"
  git -C "$CHECKOUT" cat-file blob "$blob" > "$WORK/images/$image"
  [[ "$(git -C "$CHECKOUT" hash-object "$WORK/images/$image")" == "$blob" ]]
done
for file in package.json yarn.lock LICENSE; do
  [[ "$(git -C "$CHECKOUT" hash-object "$WORK/src/frontend/$file")" == "$(git -C "$CHECKOUT" rev-parse "$PIN:src/frontend/$file")" ]]
done
printf '%s\n' "$PIN" > "$WORK/UPSTREAM_COMMIT"
printf '%s\n' "$ACTUAL_TREE" > "$WORK/UPSTREAM_FRONTEND_TREE"
trap - ERR
printf '%s\n' "$WORK"
