#!/usr/bin/env bash
# Publish a staged UPM package (with native binaries) to the `upm` branch and the annotated tag
# `upm/v<version>`, so that Git URL installs (https://github.com/<owner>/<repo>.git#upm/v<version>)
# get the binaries. Used by .github/workflows/release.yml (job upm-branch, staged package of the
# same run) and .github/workflows/upm-publish.yml (package extracted from an existing release
# tarball, without rebuilding). See docs/DISTRIBUTION.md.
#
# Usage: scripts/ci/publish_upm_branch.sh <pkg-dir> <version> <source-sha>
#   <pkg-dir>     package root (package.json at the top); its content becomes the branch tree as-is
#   <version>     package version, must equal package.json "version"
#   <source-sha>  full 40-hex commit of the main repository the package was built from
#                 (only recorded in the commit message)
# Run it inside a clone of the repository. Environment:
#   UPM_REMOTE        remote to publish to (default: origin)
#   UPM_BRANCH        branch name (default: upm)
#   UPM_GIT_NAME / UPM_GIT_EMAIL   committer + tagger (default: github-actions[bot]); passed
#                     with `git -c`, the repository configuration is not changed
#   GITHUB_STEP_SUMMARY / GITHUB_REPOSITORY   optional, for the run summary
#
# Safety: fails if the tag already exists locally or on the remote, if a file is too large for
# GitHub (95 MB guard below the 100 MB limit) or if nothing changed. The commit is built with a
# temporary index (no worktree, no local branch is created or moved) on top of the remote branch
# head; branch and tag are pushed together with a plain `git push --atomic` (never --force), so a
# non-fast-forward update is rejected and neither ref changes.
set -euo pipefail

die() { echo "::error::$*" >&2; exit 1; }

[ $# -eq 3 ] || { echo "usage: $0 <pkg-dir> <version> <source-sha>" >&2; exit 2; }
pkg_arg="$1"; version="$2"; source_sha="$3"
remote="${UPM_REMOTE:-origin}"
branch="${UPM_BRANCH:-upm}"
git_name="${UPM_GIT_NAME:-github-actions[bot]}"
git_email="${UPM_GIT_EMAIL:-41898282+github-actions[bot]@users.noreply.github.com}"

[[ "$version" =~ ^(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)\.(0|[1-9][0-9]*)(-[0-9A-Za-z-]+(\.[0-9A-Za-z-]+)*)?$ ]] \
  || die "'$version' is not a semantic version (X.Y.Z or X.Y.Z-pre)"
[[ "$source_sha" =~ ^[0-9a-f]{40}$ ]] || die "source sha '$source_sha' is not a full 40-hex commit id"
[ -d "$pkg_arg" ] || die "package directory $pkg_arg does not exist"
pkg="$(cd "$pkg_arg" && pwd -P)"
[ -f "$pkg/package.json" ] || die "$pkg/package.json missing (is $pkg_arg the package root?)"
[ ! -e "$pkg/.git" ] || die "$pkg contains .git; pass the extracted / staged package, not a checkout"

read -r pkg_name pkg_version < <(python3 -I -c '
import json, sys
d = json.load(open(sys.argv[1], encoding="utf-8"))
print(d.get("name", ""), d.get("version", ""))
' "$pkg/package.json")
[ -n "$pkg_name" ] || die "$pkg/package.json has no name"
[ "$pkg_version" = "$version" ] || die "$pkg/package.json version is '$pkg_version', expected '$version'"

git rev-parse --git-dir >/dev/null 2>&1 || die "run inside a clone of the repository"
git_dir="$(git rev-parse --absolute-git-dir)"
tag="upm/v$version"

# 1. The tag must not exist yet, locally or on the remote (an existing release is never replaced).
if git rev-parse -q --verify "refs/tags/$tag" >/dev/null; then
  die "tag $tag already exists in this clone"
fi
rc=0; git ls-remote --exit-code --tags "$remote" "refs/tags/$tag" >/dev/null || rc=$?
case "$rc" in
  0) die "tag $tag already exists on $remote" ;;
  2) ;; # not found
  *) die "git ls-remote $remote failed (exit $rc)" ;;
esac

# 2. GitHub rejects files over 100 MB.
big="$(find "$pkg" -type f -size +95M)"
[ -z "$big" ] || die "files too large for git (100 MB limit): $big"

# 3. Parent: the current head of the remote branch (none: the first commit is a root commit).
parent=""
rc=0; git ls-remote --exit-code --heads "$remote" "refs/heads/$branch" >/dev/null || rc=$?
case "$rc" in
  0) git fetch --quiet --no-tags "$remote" "refs/heads/$branch"
     parent="$(git rev-parse --verify 'FETCH_HEAD^{commit}')" ;;
  2) echo "branch $branch does not exist on $remote yet: creating it (root commit)" ;;
  *) die "git ls-remote $remote failed (exit $rc)" ;;
esac

# 4. Tree = the package content as-is (ignore rules and attribute filters do not apply: -f, and
#    the package has no .gitattributes; autocrlf off so bytes are not converted).
tmp="$(mktemp -d "${RUNNER_TEMP:-${TMPDIR:-/tmp}}/upm-index.XXXXXX")"
trap 'rm -rf "$tmp"' EXIT
(
  cd "$pkg"
  GIT_DIR="$git_dir" GIT_WORK_TREE="$pkg" GIT_INDEX_FILE="$tmp/index" \
    git -c core.autocrlf=false -c core.safecrlf=false add --all --force -- .
)
tree="$(GIT_DIR="$git_dir" GIT_INDEX_FILE="$tmp/index" git write-tree)"
nfiles="$(git ls-tree -r --name-only "$tree" | wc -l | tr -d ' ')"
[ "$nfiles" -gt 0 ] || die "the package tree is empty"
if [ -n "$parent" ] && [ "$(git rev-parse "$parent^{tree}")" = "$tree" ]; then
  die "nothing to commit: $branch already has exactly this tree"
fi

ident=(-c "user.name=$git_name" -c "user.email=$git_email")
parent_args=()
[ -z "$parent" ] || parent_args=(-p "$parent")
commit="$(git "${ident[@]}" commit-tree "$tree" ${parent_args[@]+"${parent_args[@]}"} \
  -m "upm: $pkg_name $version (from $source_sha)")"
git "${ident[@]}" tag -a "$tag" -m "$pkg_name $version for Git URL installs" "$commit"

# 5. Push branch + tag together. Plain push: a non-fast-forward update of the branch fails.
if ! git push --atomic "$remote" "$commit:refs/heads/$branch" "refs/tags/$tag"; then
  git tag -d "$tag" >/dev/null || true # only the tag created above; lets a retry run again
  die "push to $remote failed (non-fast-forward or no permission); nothing was published"
fi

echo "Published $pkg_name $version: $branch = $commit ($nfiles files, parent ${parent:-none}), tag $tag"
if [ -n "${GITHUB_STEP_SUMMARY:-}" ]; then
  {
    echo "Pushed branch \`$branch\` (\`$commit\`, $nfiles files, from \`$source_sha\`) and tag \`$tag\`."
    [ -z "${GITHUB_REPOSITORY:-}" ] || echo "Install with \`https://github.com/$GITHUB_REPOSITORY.git#$tag\`"
  } >> "$GITHUB_STEP_SUMMARY"
fi
