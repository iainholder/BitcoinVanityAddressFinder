#!/usr/bin/env bash
set -euo pipefail
cd "$(dirname "$0")"
dotnet build -c Release
dotnet run -c Release --project ../cli-tests
app=bin/Release/net10.0/vanity

search() {
    timeout 15 "$app" --threads 2 --address-only "$@"
}

reject() {
    local status=0
    timeout 5 "$app" "$@" >/dev/null || status=$?
    [[ $status == 2 ]]
}

address=$(search --network regtest --prefix --suffix z)
[[ $address == mz*z ]]
address=$(search --network testnet --ignore-case CAT)
[[ ${address,,} == *cat* ]]
address=$(search --network testnet --dictionary --ignore-case --prefix --min-length 3)
grep -iFx -f <(for ((i=3; i<${#address}; i++)); do echo "${address:1:i}"; done) \
    ../BitcoinVanityAddressFinder/Services/Dictionary.txt >/dev/null

reject --network regtest x  # redirected private key
reject --address-only --network regtest --prefix A
reject --address-only --network testnet --dictionary --prefix
reject --address-only --threads 0 x
reject --address-only --ignore-case 0
reject --address-only --dictionary x
reject --address-only --network unknown x

status=0
timeout --preserve-status -k 5 -s INT 2 "$app" --network regtest --threads 2 \
    --address-only --prefix --suffix zzzzzzzz >/dev/null || status=$?
[[ $status == 130 ]]
echo "CLI smoke tests passed."
