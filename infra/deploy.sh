#!/usr/bin/env bash
# The two passes of infra/main.bicep, with the migrations between them. Run by the deploy job of
# .github/workflows/ci.yml, signed in to Azure; the parameters come from the environment (main.bicepparam).
set -euo pipefail
cd "$(dirname "$0")"

az extension add --name containerapp --upgrade --only-show-errors

apply() {
  PUBLISH_APPS=$1 az deployment group create --resource-group "$RESOURCE_GROUP" --name "ticketgate-$2" \
    --parameters main.bicepparam --query "properties.outputs.$3.value" --output tsv
}

echo "Environment and migrations Job"
job=$(apply false prepare migrationsJob)

execution=$(az containerapp job start --resource-group "$RESOURCE_GROUP" --name "$job" --query name --output tsv)
echo "Migrations: $execution"
for _ in $(seq 60); do
  status=$(az containerapp job execution show --resource-group "$RESOURCE_GROUP" --name "$job" \
    --job-execution-name "$execution" --query properties.status --output tsv)
  case "$status" in
    Succeeded) break ;;
    Failed | Stopped | Degraded) echo "::error::The migrations ended as $status; nothing else was published."; exit 1 ;;
  esac
  sleep 10
done
[ "$status" = Succeeded ] || { echo "::error::The migrations did not finish in time; nothing else was published."; exit 1; }

echo "Apps and scheduled Jobs"
url=$(apply true publish url)

# Wakes it up, through to the database.
curl --fail --silent --show-error --retry 10 --retry-all-errors --retry-delay 6 --max-time 120 "$url/api/health"
echo
echo "Published: $url"
[ -z "${GITHUB_STEP_SUMMARY:-}" ] || echo "Published: $url" >> "$GITHUB_STEP_SUMMARY"
