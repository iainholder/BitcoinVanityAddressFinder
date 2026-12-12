# BitcoinVanityAddressFinder
Find legacy Bitcoin vanity addresses using NBitcoin. Choose the cross-platform .NET 10 CLI or the Windows WPF app.

## Command line

From the repository root with the .NET 10 SDK or newer, try a disposable RegTest search:

```sh
dotnet run --project cli -c Release -- Cat --ignore-case --network regtest --address-only
```

For subsequent runs on Linux, use the built executable directly:

```sh
cli/bin/Release/net10.0/vanity --help
cli/bin/Release/net10.0/vanity Love --prefix --threads 4
cli/bin/Release/net10.0/vanity --dictionary --min-length 4 --suffix --ignore-case --network testnet
```

**The default network is main.** The second command searches for a mainnet address starting with `1Love`. The CLI prints the address and private key in Wallet Import Format (WIF) once. Keep the terminal and its scrollback private. The CLI refuses to print keys to redirected stdout. With `--address-only`, the key is discarded. Never send funds to that address.

- Match anywhere by default. Combine `--prefix` and `--suffix` to require both ends. Prefixes skip the first address character. Dictionary matches at either end may be different words.
- Text is case-sensitive by default and accepts 1–16 Base58 characters. Base58 omits `0`, `O`, `I` and lowercase `l`. With `--ignore-case`, valid alternate letter cases can match.
- Set `--min-length` from 3 (the default) to the longest usable dictionary word. The current dictionary supports 20 characters with exact case and 22 with `--ignore-case`. Use `--ignore-case` for dictionary prefixes on TestNet and RegTest because their second address character cannot be uppercase.
- By default the search uses all but one logical processor, with at least one worker. Progress goes to stderr. Press Ctrl+C to cancel. Longer searches can take a very long time.
- Run `bash cli/smoke-test.sh` on Linux to build and test the CLI.

### Search estimates in both apps

Dictionary searches show the eligible word count before starting. For example, `--dictionary --min-length 10 --ignore-case` allows 17,683 words. When matching both ends, the prefix and suffix counts may differ by network.

The estimated average uses measured keys per second and approximate match probabilities. It accounts for case variants, word lengths and the network's first searchable character. It assumes independent interior digits and positions, so overlapping words or patterns can reduce accuracy. This is an average over repeated searches, not a countdown. Estimates of a day or longer trigger a warning without stopping the search.

### Shared search engine

Each worker draws a fresh cryptographically random starting key for every batch of 256 candidates. It computes consecutive public keys by adding the secp256k1 generator and converts the points together. Keys within a batch are related, so each search returns only one match and discards the rest. Never reuse a batch to generate multiple wallet keys.

Case-sensitive text prefixes get an additional speedup. The shared engine uses the prefix to rule out hashes before computing checksums and Base58 strings. Every potential match still goes through the full text check. Before displaying a result, the engine regenerates the address from the winning private key using NBitcoin and checks that it matches.

## Windows desktop build
Clone in and build using Visual Studio. Community Edition is free.

https://visualstudio.microsoft.com/vs/community/

## Why

>Vanity addresses are valid bitcoin addresses that contain human-readable messages. For example, 
1LoveBPzzD72PUXLzCkYAtGFYmK5vYNR33 is a valid address that contains the letters forming the word "Love" 
as the first four Base-58 letters. Vanity addresses require generating and testing billions of candidate 
private keys, until a bitcoin address with the desired pattern is found. Although there are some optimizations
in the vanity generation algorithm, the process essentially involves picking a private key at random, deriving
the public key, deriving the bitcoin address, and checking to see if it matches the desired vanity pattern, 
repeating billions of times until a match is found.

-- Andreas M. Antonopolous, Mastering Bitcoin, O'Reilly

Open source version: https://github.com/bitcoinbook/bitcoinbook/blob/develop/ch04_keys.adoc#vanity-addresses

## Features
- Search for addresses containing strings of up to 16 characters. Each letter makes the search exponentially harder.
- Search for random English words from a dictionary of 58k+.
- Case sensitivity.
- Addresses starting with a given string. Note the first character of a bitcoin address has meaning so after that character.
- Address ending with a given string.
- Multithreaded search up to the number of cores in your machine. Defaults to N-1.
- Multiple networks, currently Main, TestNet and RegTest

## Based On
- NBitcoin by Nicolas Dorier (https://github.com/MetacoSA/NBitcoin)
- MVVMLight by Laurent Bugnion (http://www.mvvmlight.net)
- NUnit (https://nunit.org/)

** Use at your own risk. Main address are valid and you're playing with real money.**
