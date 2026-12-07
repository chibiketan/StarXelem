using System.Buffers.Binary;
using StarBreaker.Common;
using StarXelem.Models;

namespace StarXelem.Services;

/// <summary>
/// Décode le contenu des conteneurs de ressources porté par les snapshots d'entité : sacs de minage, caisses de 1 SCU, minéraux minés
/// à la main, réservoirs, et soute minière d'un vaisseau. Formats vérifiés en LIVE 4.10 : Documents/2026-12-07-snapshots-donnees-encodees.md, § 3.
/// </summary>
public static class ResourceContainerSnapshot
{
    /// <summary>CRC32 (zlib) de « rsrccntr.map » : contenu d'un conteneur de ressources.</summary>
    public const uint ContainerMapNameCrc = 4_185_637_390;

    /// <summary>CRC32 (zlib) de « miningcargodata » : soute minière du vaisseau, portée par l'entité du vaisseau et non par ses sacs.</summary>
    public const uint MiningCargoNameCrc = 3_143_846_246;

    private const int QuantitySize = sizeof(long);
    private const int QualitySize = sizeof(ushort);
    private const int GuidSize = 16;
    private const int ContainerEntrySize = sizeof(uint) + QualitySize + QuantitySize;
    private const int MiningHeaderSize = QuantitySize + QuantitySize + sizeof(byte);
    private const int MiningEntrySize = GuidSize + QualitySize + QuantitySize;
    private const int MaxVarintLength = 10;

    /// <summary>
    /// Lit « rsrccntr.map » : <c>varint N</c>, puis N × {<c>u32</c> clé de ressource, <c>u16</c> qualité, <c>i64</c> µSCU},
    /// puis un <c>u32</c> dont le sens n'est pas établi (compteur de modifications ?) et qui est ignoré.
    /// </summary>
    /// <param name="data">Valeur de la variable (<c>EntityVariable.Snapshot</c>).</param>
    /// <returns>Toutes les entrées, dans l'ordre : une ressource peut y figurer plusieurs fois, avec des qualités différentes ;
    /// <c>null</c> si la valeur est tronquée.</returns>
    public static IReadOnlyList<ResourceContentEntry>? ReadContainerMap(ReadOnlySpan<byte> data)
    {
        if (!TryReadVarint(data, out var count, out var offset) || count > (ulong)((data.Length - offset) / ContainerEntrySize))
        {
            return null;
        }

        var entries = new ResourceContentEntry[(int)count];
        for (var index = 0; index < entries.Length; index++, offset += ContainerEntrySize)
        {
            var entry = data[offset..];
            entries[index] = new ResourceContentEntry(
                BinaryPrimitives.ReadUInt32LittleEndian(entry),
                BinaryPrimitives.ReadUInt16LittleEndian(entry[sizeof(uint)..]),
                BinaryPrimitives.ReadInt64LittleEndian(entry[(sizeof(uint) + QualitySize)..]));
        }

        return entries;
    }

    /// <summary>
    /// Lit « miningCargoData » (<c>CEntityComponentMiningTransactions::SMiningCargoData</c>) : <c>i64</c> capacité, <c>i64</c> quantité totale,
    /// <c>u8</c> N, puis N × {GUID du <c>ResourceType</c> sur 16 octets, <c>u16</c> qualité, <c>i64</c> µSCU}.
    /// </summary>
    /// <param name="data">Valeur de la variable (<c>EntityVariable.Snapshot</c>).</param>
    /// <returns>La soute ; <c>null</c> si la valeur est tronquée.</returns>
    public static MiningCargoContent? ReadMiningCargo(ReadOnlySpan<byte> data)
    {
        if (data.Length < MiningHeaderSize)
        {
            return null;
        }

        var count = data[QuantitySize + QuantitySize];
        if (data.Length < MiningHeaderSize + count * MiningEntrySize)
        {
            return null;
        }

        var entries = new ResourceContentEntry[count];
        var offset = MiningHeaderSize;
        for (var index = 0; index < entries.Length; index++, offset += MiningEntrySize)
        {
            var entry = data[offset..];
            entries[index] = new ResourceContentEntry(
                ResourceKey(entry[..GuidSize]),
                BinaryPrimitives.ReadUInt16LittleEndian(entry[GuidSize..]),
                BinaryPrimitives.ReadInt64LittleEndian(entry[(GuidSize + QualitySize)..]));
        }

        return new MiningCargoContent(
            BinaryPrimitives.ReadInt64LittleEndian(data),
            BinaryPrimitives.ReadInt64LittleEndian(data[QuantitySize..]),
            entries);
    }

    /// <summary>
    /// Clé d'une ressource : CRC32C des 16 octets du GUID de son <c>ResourceType</c>, tels qu'ils figurent dans le snapshot comme dans
    /// <see cref="CigGuid"/>. C'est la clé de « rsrccntr.map », et celle de la table <c>Resources</c>.
    /// </summary>
    private static uint ResourceKey(ReadOnlySpan<byte> guid) => Crc32c.FromSpan(guid);

    private static bool TryReadVarint(ReadOnlySpan<byte> data, out ulong value, out int length)
    {
        value = 0;
        for (length = 0; length < data.Length && length < MaxVarintLength; length++)
        {
            var current = data[length];
            value |= (ulong)(current & 0x7F) << (7 * length);
            if ((current & 0x80) == 0)
            {
                length++;
                return true;
            }
        }

        return false;
    }
}
