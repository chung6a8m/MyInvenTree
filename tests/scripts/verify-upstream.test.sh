#!/usr/bin/env bash
set -euo pipefail

REPO_ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd -P)"
VERIFY_SCRIPT="${REPO_ROOT}/scripts/verify-upstream.sh"
PINNED_SHA='0a803ef22a736a479439a73d4776ed26abb59924'
TMP_DIR="$(mktemp -d)"
trap 'rm -rf "$TMP_DIR"' EXIT

expect_failure() {
  local name="$1" checkout="$2" message="$3" output status
  set +e
  output="$(UPSTREAM_DIR="$checkout" bash "$VERIFY_SCRIPT" 2>&1)"
  status=$?
  set -e
  if [[ "$status" -eq 0 ]] || ! grep -Fq "$message" <<< "$output"; then
    printf 'FAIL %s: expected non-zero and message %q, got exit %s: %s\n' \
      "$name" "$message" "$status" "$output" >&2
    exit 1
  fi
  printf 'PASS %s (exit %s)\n' "$name" "$status"
}

expect_failure 'missing checkout' "$TMP_DIR/missing" 'Missing upstream checkout'
mkdir -p "$TMP_DIR/not-a-repo"
expect_failure 'non-git directory' "$TMP_DIR/not-a-repo" 'Not an independent Git checkout'

git init -q "$TMP_DIR/wrong"
git -C "$TMP_DIR/wrong" -c user.name=BaselineTest -c user.email=baseline@example.invalid \
  commit --allow-empty -qm 'wrong commit'
expect_failure 'wrong commit SHA' "$TMP_DIR/wrong" 'Upstream SHA mismatch'
mkdir -p "$TMP_DIR/wrong/nested"
expect_failure 'nested directory is not checkout root' "$TMP_DIR/wrong/nested" 'Not an independent Git checkout'

# Git hooks and callers can export repository-local environment variables.
(
  export GIT_DIR="$TMP_DIR/wrong/.git" GIT_WORK_TREE="$TMP_DIR/not-a-repo"
  expect_failure 'foreign Git environment' "$TMP_DIR/not-a-repo" 'Not an independent Git checkout'
)
git init -q "$TMP_DIR/unborn"
expect_failure 'unborn HEAD' "$TMP_DIR/unborn" 'Cannot resolve HEAD to a commit'

if [[ -n "${UPSTREAM_TEST_REAL_DIR:-}" ]]; then
  output="$(cd "$TMP_DIR" && UPSTREAM_DIR="$UPSTREAM_TEST_REAL_DIR" bash "$VERIFY_SCRIPT")"
  if ! grep -Fq "$PINNED_SHA" <<< "$output"; then
    printf 'FAIL real upstream checkout: expected %s, got %s\n' "$PINNED_SHA" "$output" >&2
    exit 1
  fi
  printf 'PASS authentic upstream checkout (%s)\n' "$PINNED_SHA"
  output="$(cd "$TMP_DIR" && GIT_DIR="$TMP_DIR/wrong/.git" GIT_WORK_TREE="$TMP_DIR/wrong" \
    UPSTREAM_DIR="$UPSTREAM_TEST_REAL_DIR" bash "$VERIFY_SCRIPT")"
  if ! grep -Fq "$PINNED_SHA" <<< "$output"; then
    printf 'FAIL authentic upstream checkout with foreign Git environment: %s\n' "$output" >&2
    exit 1
  fi
  printf 'PASS authentic upstream checkout with foreign Git environment\n'
else
  printf 'SKIP authentic upstream checkout (set UPSTREAM_TEST_REAL_DIR after cloning 1.7.6)\n'
fi
