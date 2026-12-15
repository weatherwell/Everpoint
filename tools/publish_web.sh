#!/bin/bash
# Builds the web app into dist/web and, when asked, uploads it to Cloudflare Pages.
#   tools/publish_web.sh            only build
#   tools/publish_web.sh --deploy   build and upload to the test site (needs `npx wrangler@4 login --scopes account:read user:read pages:write` once)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
PUB="$ROOT/dist/publish-web"
SITE="$ROOT/dist/web"
PROJECT="everpoint-dev"

# Not trimmed: the trimmer needs the .NET runtime 10.0.16 installed, and the library is saved through reflection,
# which trimming could break.
rm -rf "$PUB" "$SITE"
dotnet publish "$ROOT/src/Everpoint.Browser/Everpoint.Browser.csproj" -c Release -p:PublishTrimmed=false -o "$PUB" -v q
cp -R "$PUB/wwwroot" "$SITE"
# Cloudflare compresses by itself
find "$SITE" -type f \( -name "*.br" -o -name "*.gz" \) -delete

# The .wasm files carry a hash in their names: kept by the browser for good, a new build has new names.
# The test site stays out of search engines.
cat > "$SITE/_headers" <<'HEADERS'
/*
  X-Robots-Tag: noindex
/_framework/*.wasm
  Cache-Control: public, max-age=31536000, immutable
HEADERS

# Pages takes files up to 25 MiB
BIG="$(find "$SITE" -type f -size +25600k)"
if [ -n "$BIG" ]; then echo "Too big for Cloudflare Pages: $BIG" >&2; exit 1; fi
echo "Built: $SITE ($(du -sh "$SITE" | cut -f1), $(find "$SITE" -type f | wc -l | tr -d ' ') files)"

if [ "${1:-}" = "--deploy" ]; then
  npx --yes wrangler@4 pages deploy "$SITE" --project-name "$PROJECT" --branch main --commit-dirty=true
fi
