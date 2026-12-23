#!/usr/bin/env bash
set -euo pipefail
base=http://localhost:5088
for i in {1..60}; do if curl -fsS "$base/health"; then break; fi; sleep 2; done
curl -fsS "$base/health" | jq -e '.database == "TechSupport"'
refs=$(curl -fsS "$base/api/lookups")
user=$(jq '.users[0].id' <<< "$refs"); category=$(jq '.categories[0].id' <<< "$refs"); specialist=$(jq '.specialists[0].id' <<< "$refs"); status=$(jq '.statuses[]|select(.name=="Выполнена")|.id' <<< "$refs")
created=$(curl -fsS -X POST "$base/api/tickets" -H 'Content-Type: application/json' --data "{\"description\":\"CI smoke test\",\"userId\":$user,\"categoryId\":$category}")
id=$(jq '.id' <<< "$created")
curl -fsS "$base/api/tickets" | jq -e --argjson id "$id" '.[]|select(.id==$id and .description=="CI smoke test")'
curl -fsS -X PUT "$base/api/tickets/$id" -H 'Content-Type: application/json' --data "{\"statusId\":$status,\"specialistId\":$specialist,\"comment\":\"Verified\"}"
curl -fsS "$base/api/tickets" | jq -e --argjson id "$id" '.[]|select(.id==$id and .comment=="Verified" and .status=="Выполнена" and .completed!=null)'
echo 'PASS: ticket created, read and updated in SQL Server'
