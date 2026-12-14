#!/usr/bin/env bash
set -euo pipefail

# The P0 baseline must not silently follow a moving tag or a local branch.
PINNED_SHA='0a803ef22a736a479439a73d4776ed26abb59924'
REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
CHECKOUT="${UPSTREAM_DIR:-.upstream/inventree}"
if [[ "$CHECKOUT" != /* ]]; then
  CHECKOUT="${REPO_ROOT}/${CHECKOUT}"
fi

if ! command -v git >/dev/null 2>&1; then
  printf 'ERROR: git is required to verify the upstream baseline.\n' >&2
  exit 2
fi
if [[ ! -d "$CHECKOUT" ]]; then
  printf 'ERROR: Missing upstream checkout: %s\n' "$CHECKOUT" >&2
  printf 'Clone InvenTree 1.7.6 into .upstream/inventree; see UPSTREAM.md.\n' >&2
  exit 1
fi

# Ignore repository-local Git state inherited from hooks or another checkout.
GIT_LOCAL_ENV="$(git rev-parse --local-env-vars)"
while IFS= read -r var; do
  unset "$var"
done <<< "$GIT_LOCAL_ENV"

CHECKOUT="$(cd "$CHECKOUT" && pwd -P)"
if ! GIT_ROOT="$(git -C "$CHECKOUT" rev-parse --show-toplevel 2>/dev/null)"; then
  printf 'ERROR: Not an independent Git checkout: %s\n' "$CHECKOUT" >&2
  exit 1
fi
GIT_ROOT="$(cd "$GIT_ROOT" && pwd -P)"
if [[ "$GIT_ROOT" != "$CHECKOUT" ]]; then
  printf 'ERROR: Not an independent Git checkout: %s (repository root: %s)\n' \
    "$CHECKOUT" "$GIT_ROOT" >&2
  exit 1
fi
if ! ACTUAL_SHA="$(git -C "$CHECKOUT" rev-parse --verify 'HEAD^{commit}' 2>/dev/null)"; then
  printf 'ERROR: Cannot resolve HEAD to a commit: %s\n' "$CHECKOUT" >&2
  exit 1
fi
if [[ "$ACTUAL_SHA" != "$PINNED_SHA" ]]; then
  printf 'ERROR: Upstream SHA mismatch. Expected %s, got %s\n' \
    "$PINNED_SHA" "$ACTUAL_SHA" >&2
  exit 1
fi

printf 'Upstream baseline verified: InvenTree 1.7.6 @ %s (%s)\n' \
  "$ACTUAL_SHA" "$CHECKOUT"
