# The usage guard: keeps the demo inside the free monthly quota of Azure Container Apps, which has no spending limit
# of its own. A scheduled Job (main.bicep) runs it in the Azure CLI's image: past the limit it stops both apps, and in
# a new month, with the quota renewed, it starts them again. It also starts apps stopped by hand: to keep the demo off,
# suspend this Job too.
#
# Free per month and subscription: 180,000 vCPU-seconds, twice that in GiB-seconds (each app has twice as many GiB as
# vCPUs, so both run out together) and 2 million requests.
set -euo pipefail

: "${RESOURCE_GROUP_ID:?}" "${APPS:?}"
# What the apps may use. The rest of the quota is for the Jobs and for what happens between two runs.
cpu_limit=${CPU_LIMIT:-120000}
request_limit=${REQUEST_LIMIT:-1600000}

# In Azure, as the Job's identity; elsewhere, as whoever is signed in.
if [ -n "${AZURE_CLIENT_ID:-}" ]; then
  az login --identity --client-id "$AZURE_CLIENT_ID" --output none
fi

month=$(date -u +%Y-%m-01T00:00:00Z)
now=$(date -u +%Y-%m-%dT%H:%M:%SZ)

# metric <app> <name> <aggregation> <grain>: this month's values, added up. Without an answer the run fails: an unknown
# use is never taken for none.
metric() {
  local total
  total=$(az monitor metrics list --resource "$RESOURCE_GROUP_ID/providers/Microsoft.App/containerApps/$1" \
    --metric "$2" --aggregation "$3" --interval "$4" --start-time "$month" --end-time "$now" \
    --query "sum(value[0].timeseries[].data[].${3,,}[])" --output tsv | tr -d '\r')
  [[ $total =~ ^[0-9]+(\.[0-9]+)?$ ]] || { echo "No $2 of $1: got '$total'" >&2; return 1; }
  echo "${total%.*}"
}

cpu=0
requests=0
for app in $APPS; do
  # Minutes awake, at a quarter of a vCPU.
  minutes=$(metric "$app" Replicas Maximum PT1M)
  calls=$(metric "$app" Requests Total P1D)
  echo "$app: $minutes minutes awake, $calls requests"
  cpu=$((cpu + minutes * 15))
  requests=$((requests + calls))
done
echo "This month: $cpu of $cpu_limit vCPU-seconds, $requests of $request_limit requests"

if [ "$cpu" -ge "$cpu_limit" ] || [ "$requests" -ge "$request_limit" ]; then
  action=stop unwanted=Running
else
  action=start unwanted=Stopped
fi

for app in $APPS; do
  url="https://management.azure.com$RESOURCE_GROUP_ID/providers/Microsoft.App/containerApps/$app"
  status=$(az rest --method get --url "$url?api-version=2024-03-01" --query properties.runningStatus --output tsv | tr -d '\r')
  if [ "$status" = "$unwanted" ]; then
    az rest --method post --url "$url/$action?api-version=2024-03-01" --output none
    echo "$app: $action"
  else
    echo "$app: $status, nothing to do"
  fi
done
