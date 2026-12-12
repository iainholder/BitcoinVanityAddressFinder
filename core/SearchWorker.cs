using System.Security.Cryptography;
using NBitcoin;
using NBitcoin.Crypto;
using NBitcoin.DataEncoders;
using NBitcoin.Secp256k1;

namespace Vanity.Core;

internal sealed class SearchWorker(Network network, Func<string, bool> matches, PrefixFilter? filter)
{
    private const int BatchSize = 256;
    private static readonly GE Generator = GetGenerator();
    private readonly GEJ[] points = new GEJ[BatchSize];
    private readonly GE[] normalized = new GE[BatchSize];
    private readonly byte[] payload = new byte[21];

    private static GE GetGenerator()
    {
        Span<byte> one = stackalloc byte[32];
        one.Clear();
        one[^1] = 1;
        using var key = ECPrivKey.Create(one);
        return key.CreatePubKey().Q;
    }

    // A fresh random k per batch. Only one result may ever be returned:
    // private keys within a batch are related by their offsets.
    public Key? SearchBatch(out int attempts)
    {
        attempts = 0;
        Span<byte> secret = stackalloc byte[32];
        try
        {
            RandomNumberGenerator.Fill(secret);
            if (!ECPrivKey.TryCreate(secret, out var seed)) return null;
            using (seed)
            {
                // (k + i)G = kG + iG. Convert the whole batch with one field inversion.
                points[0] = seed.CreatePubKey().Q.ToGroupElementJacobian();
                for (int i = 1; i < BatchSize; i++)
                {
                    points[i] = points[i - 1].AddVariable(Generator);
                    if (points[i].IsInfinity) return null;
                }
                GE.SetAllGroupElementJacobianVariable(normalized, points, BatchSize);

                payload[0] = network == Network.Main ? (byte)0 : (byte)111;
                Span<byte> compressed = stackalloc byte[33];
                for (int i = 0; i < BatchSize; i++)
                {
                    ECPubKey.Serialize(normalized[i], true, compressed, out _);
                    attempts++;
                    var hash = Hashes.Hash160RawBytes(compressed);
                    if (filter != null && !filter.Allows(hash)) continue;
                    hash.CopyTo(payload, 1);
                    string address = Encoders.Base58Check.EncodeData(payload);
                    if (!matches(address)) continue;
                    return Verify(seed, i, address);
                }
                return null;
            }
        }
        finally
        {
            CryptographicOperations.ZeroMemory(secret);
        }
    }

    private Key Verify(ECPrivKey seed, int offset, string address)
    {
        Span<byte> tweak = stackalloc byte[32];
        tweak.Clear();
        tweak[^1] = checked((byte)offset);
        using var winner = seed.TweakAdd(tweak);
        byte[] bytes = new byte[32];
        try
        {
            winner.WriteToSpan(bytes);
            var key = new Key(bytes);
            if (key.PubKey.GetAddress(ScriptPubKeyType.Legacy, network).ToString() == address)
                return key;
            key.Dispose();
            throw new InvalidOperationException("Candidate key failed address verification.");
        }
        finally
        {
            CryptographicOperations.ZeroMemory(bytes);
        }
    }
}
