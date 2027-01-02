cd web && npx vitest run $(cat ../.autowin-tmp/conv-3390/rouges.txt) > ../.autowin-tmp/conv-3390/v.log 2>&1; cd ..; python -X utf8 .autowin-tmp/conv-3390/fixer.py
