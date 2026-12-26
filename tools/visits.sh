#!/bin/zsh
# How many people opened the app, day by day (the main site; --dev for the test site): devices, new ones, phones.
set -e
DB=everpoint-community; [ "$1" = "--dev" ] && DB=everpoint-community-dev
cd "$(dirname "$0")/../server"
npx wrangler d1 execute "$DB" --remote --command "SELECT day,
  SUM(CASE kind WHEN 'devices' THEN n END) AS people,
  SUM(CASE kind WHEN 'new' THEN n END) AS new,
  SUM(CASE kind WHEN 'phones' THEN n END) AS phones
FROM visits GROUP BY day ORDER BY day DESC LIMIT 60"
