#!/bin/bash
# Builds the web app into ~/Library/Caches/Everpoint/web (not under iCloud Drive, which leaves "main 2.js" copies behind) and, when asked, uploads it to Cloudflare Pages.
#   tools/publish_web.sh            only build
#   tools/publish_web.sh --deploy   build and upload to the test site (needs `npx wrangler@4 login --scopes account:read user:read pages:write` once)
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$HOME/Library/Caches/Everpoint"
PUB="$OUT/publish-web"
SITE="$OUT/web"
PROJECT="everpoint-dev"

rm -rf "$PUB" "$SITE"
dotnet publish "$ROOT/src/Everpoint.Browser/Everpoint.Browser.csproj" -c Release -o "$PUB" -v q
cp -R "$PUB/wwwroot" "$SITE"
# Cloudflare compresses by itself
find "$SITE" -type f \( -name "*.br" -o -name "*.gz" \) -delete

# The scripts that start everything have the same names in every build: their addresses get this build's number, or a
# browser would start the new app with a script it kept from the old one
BUILD="$(cat "$SITE/main.js" "$SITE/_framework/dotnet.js" | shasum | cut -c1-12)"
sed -i '' "s|\./main\.js|./main.js?v=$BUILD|" "$SITE/index.html"
sed -i '' "s|_framework/dotnet\.js|_framework/dotnet.js?v=$BUILD|" "$SITE/main.js"
grep -q "main.js?v=$BUILD" "$SITE/index.html" && grep -q "dotnet.js?v=$BUILD" "$SITE/main.js"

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
  # a weak connection drops the upload now and then: try again, the files that got through are not sent twice
  for try in 1 2 3 4 5 6; do
    npx --yes wrangler@4 pages deploy "$SITE" --project-name "$PROJECT" --branch main --commit-dirty=true && exit 0
    echo "Upload failed (attempt $try)" >&2
    sleep 15
  done
  exit 1
fi
