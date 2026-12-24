#!/usr/bin/env bash
# Runs the end-to-end tests against the highest `datalust/seq` build of each minor version, from 2025.1.14117 onwards.
#
#   ./build/EndToEnd-Tags.sh [-n COUNT] [-s] [-d] [-l LICENSE_FILE] [TEST_CASE...]
#
#   -n COUNT         test only the newest COUNT minor versions (default all)
#   -s               stable builds only; skip `-pre` tags
#   -d               dry run: list the tags and exit
#   -l LICENSE_FILE  license certificate, to include the multi-user tests
#   TEST_CASE        test case filters, passed through to SeqCli.EndToEnd
#
# Moving tags (`latest`, `2026.2`) and architecture-specific tags are skipped, since they duplicate other builds.
# Runs are sequential because the tests always listen on the same ports. Requires bash, curl, jq, docker, and dotnet.
set -euo pipefail

minimum=2025.1.14117 count=0 pre='(-pre)?' dry_run=false license=/dev/null
while getopts 'n:sdl:h' opt; do
    case $opt in
        n) count=$OPTARG ;;
        s) pre='' ;;
        d) dry_run=true ;;
        l) license=$(realpath -e "$OPTARG") ;;
        h) sed -n '2,/^set /{/^set /d;s/^# \{0,1\}//;p}' "$0"; exit 0 ;;
        *) exit 2 ;;
    esac
done
shift $((OPTIND - 1))
[[ $count =~ ^(0|[1-9][0-9]*)$ ]] || { echo "COUNT must be a number" >&2; exit 2; }

cd "$(dirname "$0")/.."
project=test/SeqCli.EndToEnd/SeqCli.EndToEnd.csproj

# Read every page: publish order isn't version order, since older minor versions can still receive patches.
all_tags=''
url='https://hub.docker.com/v2/repositories/datalust/seq/tags?page_size=100'
while [[ -n $url ]]; do
    page=$(curl -fsSL --retry 3 --max-time 30 "$url")
    all_tags+=$(jq -r '.results[].name' <<<"$page")$'\n'
    url=$(jq -r '.next // empty' <<<"$page")
done

# Highest version first, keeping the first build seen for each `major.minor`, and nothing older than the minimum.
mapfile -t tags < <(grep -E "^[0-9]{4}\.[0-9]+\.[0-9]+$pre\$" <<<"$all_tags" | sort -t. -k1,1nr -k2,2nr -k3,3nr |
    awk -F. -v count="$count" -v minimum="$minimum" '
        BEGIN { split(minimum, m, ".") }
        $1 != m[1] ? $1 < m[1] : $2 != m[2] ? $2 < m[2] : $3 + 0 < m[3] + 0 { next }
        !seen[$1 "." $2]++ && (count == 0 || ++n <= count)')
[[ ${#tags[@]} -gt 0 ]] || { echo "No matching tags were found" >&2; exit 1; }

printf 'datalust/seq:%s\n' "${tags[@]}"
if $dry_run; then exit 0; fi

args=(--docker-server)
[[ $license == /dev/null ]] || args+=(--license-certificate-stdin)

logs=$(mktemp -d "${TMPDIR:-/tmp}/seqcli-e2e.XXXXXX")
echo "Logs: $logs"

dotnet build "$project"

# Failed pulls are reported per tag, below.
echo "Pulling images..."
printf '%s\n' "${tags[@]}" | xargs -P 3 -I{} sh -c 'docker pull -q "datalust/seq:$1" >"$2/$1.pull.log" 2>&1 || touch "$2/$1.pull-failed"' _ {} "$logs"

results=() failed=0
for tag in "${tags[@]}"; do
    echo "=== datalust/seq:$tag"
    start=$SECONDS
    if [[ -e $logs/$tag.pull-failed ]]; then
        cat "$logs/$tag.pull.log"
        result='PULL FAILED'
    elif dotnet run --no-build --project "$project" -- "${args[@]}" "--docker-tag=$tag" "$@" <"$license" 2>&1 | tee "$logs/$tag.log"; then
        result=PASS
    else
        result=FAIL
    fi
    [[ $result == PASS ]] || failed=1
    results+=("$(printf '%-20s %-12s %ss' "$tag" "$result" $((SECONDS - start)))")
done

echo
echo "=== Summary (logs: $logs)"
printf '%s\n' "${results[@]}"
exit $failed
