#!/bin/bash
# Builds the web app into ~/Library/Caches/Everpoint/web (not under iCloud Drive, which leaves "main 2.js" copies behind) and, when asked, uploads it to Cloudflare Pages.
#   tools/publish_web.sh            only build
#   tools/publish_web.sh --release  build and upload to the main site, everpoint.me
#   tools/publish_web.sh --deploy   build and upload to the test site (needs `npx wrangler@4 login --scopes account:read user:read pages:write` once)
#   PAGES_BRANCH=release-preview tools/publish_web.sh --deploy   a preview beside the test site, which stays as it is
set -euo pipefail
ROOT="$(cd "$(dirname "$0")/.." && pwd)"
OUT="$HOME/Library/Caches/Everpoint"
PUB="$OUT/publish-web"
SITE="$OUT/web"
case "${1:-}" in
  "") PROJECT="" ;;
  --deploy) PROJECT="everpoint-dev" ;;  # dev.everpoint.me
  --release) PROJECT="everpoint" ;;     # everpoint.me
  *) echo "Unknown option: $1" >&2; exit 1 ;;
esac

rm -rf "$PUB" "$SITE"
dotnet publish "$ROOT/src/Everpoint.Browser/Everpoint.Browser.csproj" -c Release -o "$PUB" -v q
cp -R "$PUB/wwwroot" "$SITE"
find "$SITE" -type f \( -name "*.br" -o -name "*.gz" \) -delete

# what the loading bar counts up to: the unpacked size of everything the start downloads (of the language data the
# browser takes one file of three)
TOTAL="$(cd "$SITE/_framework" && find . -type f \( -name "*.wasm" -o -name "icudt_EFIGS*" \) -exec stat -f %z {} + | awk '{s+=$1} END {print s}')"
sed -i '' "s|const TOTAL_BYTES = 0;|const TOTAL_BYTES = $TOTAL;|" "$SITE/main.js"
grep -q "TOTAL_BYTES = $TOTAL;" "$SITE/main.js"

# The scripts that start everything have the same names in every build: their addresses get this build's number, or a
# browser would start the new app with a script it kept from the old one
BUILD="$(cat "$SITE/main.js" "$SITE/_framework/dotnet.js" | shasum | cut -c1-12)"
sed -i '' "s|\./main\.js|./main.js?v=$BUILD|" "$SITE/index.html"
sed -i '' "s|_framework/dotnet\.js|_framework/dotnet.js?v=$BUILD|" "$SITE/main.js"
grep -q "main.js?v=$BUILD" "$SITE/index.html" && grep -q "dotnet.js?v=$BUILD" "$SITE/main.js"

# The .wasm files carry a hash in their names: kept by the browser for good, a new build has new names. The two scripts
# that name them are asked again each time (an unchanged one costs a short answer): fetched while a new build was
# still spreading over Cloudflare, one could otherwise stay hours with the old names under the new number.
# The test site stays out of search engines; the main one is open to them (since 19 Dec 2026).
if [ "$PROJECT" != "everpoint" ]; then printf '/*\n  X-Robots-Tag: noindex\n' > "$SITE/_headers"; else : > "$SITE/_headers"; fi
cat >> "$SITE/_headers" <<'HEADERS'
/licenses.txt
  Content-Type: text/plain; charset=utf-8
/_framework/dotnet.js
  Cache-Control: no-cache
/main.js
  Cache-Control: no-cache
/_framework/*.wasm
  Cache-Control: public, max-age=31536000, immutable
  Content-Encoding: br
/_framework/*.dat
  Cache-Control: public, max-age=31536000, immutable
  Content-Encoding: br
HEADERS

# What goes to Cloudflare: the same site with the big files already packed, as tightly as Brotli can (the build has made
# those .br files). Cloudflare's own quick packing leaves them a third bigger, and the .dat files not packed at all.
UP="$OUT/web-upload"
rm -rf "$UP"
cp -R "$SITE" "$UP"
for f in "$UP"/_framework/*.wasm "$UP"/_framework/*.dat "$UP"/_framework/*/*.wasm; do
  [ -f "$f" ] || continue
  cp "$PUB/wwwroot/${f#"$UP/"}.br" "$f" # no .br: stop here, the headers above promise one
done

# Pages takes files up to 25 MiB
BIG="$(find "$UP" -type f -size +25600k)"
if [ -n "$BIG" ]; then echo "Too big for Cloudflare Pages: $BIG" >&2; exit 1; fi
echo "Built: $SITE ($(du -sh "$SITE" | cut -f1), $(find "$SITE" -type f | wc -l | tr -d ' ') files)"

if [ -n "$PROJECT" ]; then
  # a weak connection drops the upload now and then: try again, the files that got through are not sent twice
  # and the catalogue's server part (server/functions), which wrangler takes from the folder it runs in; the test site
  # also gets its settings (Community open, with its database)
  STAGE="$OUT/server-stage"
  rm -rf "$STAGE"
  mkdir -p "$STAGE"
  # the pieces' pages: the Featured catalogue written out for them, then the functions with what they share
  dotnet run --project "$ROOT/tools/SiteData" -- "$ROOT/server/lib/featured.js"
  cp -R "$ROOT/server/functions" "$ROOT/server/lib" "$STAGE/"
  if [ "$PROJECT" = "everpoint-dev" ]; then cp "$ROOT/server/wrangler.dev.toml" "$STAGE/wrangler.toml"; fi
  if [ "$PROJECT" = "everpoint" ]; then cp "$ROOT/server/wrangler.release.toml" "$STAGE/wrangler.toml"; fi
  cd "$STAGE"
  for try in 1 2 3 4 5 6; do
    npx --yes wrangler@4 pages deploy "$UP" --project-name "$PROJECT" --branch "${PAGES_BRANCH:-main}" --commit-dirty=true && exit 0
    echo "Upload failed (attempt $try)" >&2
    sleep 15
  done
  exit 1
fi
