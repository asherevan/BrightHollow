using Godot;
using System;
using System.IO;
using System.IO.Compression;

public sealed class ChunkSaveData
{
    public int[,,] BlockIds { get; init; }
    public int[,] SurfaceHeights { get; init; }
}

public static class ChunkSaver
{
    private const string BaseSavePath = "user://saves/";
    private const int ChunkFileMagic = -1129270851;
    private const int ChunkFileVersion = 1;
    private static readonly object SaveLock = new();

    private static string GetWorldPath(string worldName)
    {
        var path = ProjectSettings.GlobalizePath($"{BaseSavePath}{worldName}/");
        Directory.CreateDirectory(path);
        return path;
    }

    private static string GetChunkPath(string worldName)
    {
        var path = Path.Combine(GetWorldPath(worldName), "chunks");
        Directory.CreateDirectory(path);
        return path;
    }

    public static bool TryLoadWorldSeed(string worldName, out int seed)
    {
        var filePath = Path.Combine(GetWorldPath(worldName), "world.dat");
        if (!File.Exists(filePath))
        {
            seed = 0;
            return false;
        }

        using var reader = new BinaryReader(File.Open(filePath, FileMode.Open, System.IO.FileAccess.Read));
        seed = reader.ReadInt32();
        return true;
    }

    public static void SaveWorldSeed(string worldName, int seed)
    {
        lock (SaveLock)
        {
            SaveWorldSeedCore(worldName, seed);
        }
    }

    public static float? LoadWorldTime(string worldName)
    {
        var filePath = Path.Combine(GetWorldPath(worldName), "time.dat");
        if (!File.Exists(filePath))
        {
            return null;
        }

        using var reader = new BinaryReader(File.Open(filePath, FileMode.Open, System.IO.FileAccess.Read));
        var time = reader.ReadSingle();
        if (!float.IsFinite(time))
        {
            throw new InvalidDataException($"Saved time of day for '{worldName}' is invalid.");
        }
        return time;
    }

    public static void SaveWorldTime(string worldName, float time)
    {
        lock (SaveLock)
        {
            var filePath = Path.Combine(GetWorldPath(worldName), "time.dat");
            var temporaryPath = filePath + ".tmp";
            using (var writer = new BinaryWriter(File.Open(temporaryPath, FileMode.Create, System.IO.FileAccess.Write)))
            {
                writer.Write(time);
            }
            File.Move(temporaryPath, filePath, true);
        }
    }

    private static void SaveWorldSeedCore(string worldName, int seed)
    {
        var filePath = Path.Combine(GetWorldPath(worldName), "world.dat");
        var temporaryPath = filePath + ".tmp";
        using (var writer = new BinaryWriter(File.Open(temporaryPath, FileMode.Create, System.IO.FileAccess.Write)))
        {
            writer.Write(seed);
        }
        File.Move(temporaryPath, filePath, true);
    }

    public static Vector3? LoadPlayerPosition(string worldName)
    {
        var filePath = Path.Combine(GetWorldPath(worldName), "player.dat");
        if (!File.Exists(filePath))
        {
            return null;
        }

        using var reader = new BinaryReader(File.Open(filePath, FileMode.Open, System.IO.FileAccess.Read));
        var position = new Vector3(reader.ReadSingle(), reader.ReadSingle(), reader.ReadSingle());
        if (!float.IsFinite(position.X) || !float.IsFinite(position.Y) || !float.IsFinite(position.Z))
        {
            throw new InvalidDataException($"Saved player position for '{worldName}' is invalid.");
        }
        return position;
    }

    public static void SavePlayerPosition(string worldName, Vector3 position)
    {
        lock (SaveLock)
        {
            SavePlayerPositionCore(worldName, position);
        }
    }

    private static void SavePlayerPositionCore(string worldName, Vector3 position)
    {
        var filePath = Path.Combine(GetWorldPath(worldName), "player.dat");
        var temporaryPath = filePath + ".tmp";
        using (var writer = new BinaryWriter(File.Open(temporaryPath, FileMode.Create, System.IO.FileAccess.Write)))
        {
            writer.Write(position.X);
            writer.Write(position.Y);
            writer.Write(position.Z);
        }
        File.Move(temporaryPath, filePath, true);
    }

    public static void SaveChunk(string worldName, int chunkX, int chunkZ, int[,,] blockIds, int[,] surfaceHeights)
    {
        lock (SaveLock)
        {
            SaveChunkCore(worldName, chunkX, chunkZ, blockIds, surfaceHeights);
        }
    }

    private static void SaveChunkCore(string worldName, int chunkX, int chunkZ, int[,,] blockIds, int[,] surfaceHeights)
    {
        var filePath = Path.Combine(GetChunkPath(worldName), $"{chunkX}.{chunkZ}.dat");
        var temporaryPath = filePath + ".tmp";
        var sizeX = blockIds.GetLength(0);
        var sizeY = blockIds.GetLength(1);
        var sizeZ = blockIds.GetLength(2);

        using (var fileStream = new FileStream(temporaryPath, FileMode.Create, System.IO.FileAccess.Write))
        using (var gzipStream = new GZipStream(fileStream, CompressionMode.Compress))
        using (var writer = new BinaryWriter(gzipStream))
        {
            writer.Write(ChunkFileMagic);
            writer.Write(ChunkFileVersion);
            writer.Write(sizeX);
            writer.Write(sizeY);
            writer.Write(sizeZ);

            for (var x = 0; x < sizeX; x++)
            {
                for (var z = 0; z < sizeZ; z++)
                {
                    writer.Write(surfaceHeights[x, z]);
                }
            }

            for (var x = 0; x < sizeX; x++)
            {
                for (var y = 0; y < sizeY; y++)
                {
                    for (var z = 0; z < sizeZ; z++)
                    {
                        writer.Write(blockIds[x, y, z]);
                    }
                }
            }
        }

        File.Move(temporaryPath, filePath, true);
    }

    public static ChunkSaveData LoadChunk(string worldName, int chunkX, int chunkZ)
    {
        var filePath = Path.Combine(GetChunkPath(worldName), $"{chunkX}.{chunkZ}.dat");
        if (!File.Exists(filePath))
        {
            return null;
        }

        using var fileStream = new FileStream(filePath, FileMode.Open, System.IO.FileAccess.Read);
        using var gzipStream = new GZipStream(fileStream, CompressionMode.Decompress);
        using var reader = new BinaryReader(gzipStream);

        var firstHeader = reader.ReadInt32();
        int sizeX;
        int sizeY;
        int sizeZ;
        int[,] surfaceHeights = null;

        if (firstHeader == ChunkFileMagic)
        {
            var version = reader.ReadInt32();
            if (version != ChunkFileVersion)
            {
                throw new InvalidDataException($"Unsupported chunk save version {version} in '{filePath}'.");
            }

            sizeX = reader.ReadInt32();
            sizeY = reader.ReadInt32();
            sizeZ = reader.ReadInt32();
            ValidateDimensions(sizeX, sizeY, sizeZ, filePath);
            surfaceHeights = new int[sizeX, sizeZ];
            for (var x = 0; x < sizeX; x++)
            {
                for (var z = 0; z < sizeZ; z++)
                {
                    surfaceHeights[x, z] = reader.ReadInt32();
                }
            }
        }
        else
        {
            // Older saves contain only the three dimensions followed by block IDs.
            sizeX = firstHeader;
            sizeY = reader.ReadInt32();
            sizeZ = reader.ReadInt32();
            ValidateDimensions(sizeX, sizeY, sizeZ, filePath);
        }

        var blockIds = new int[sizeX, sizeY, sizeZ];
        for (var x = 0; x < sizeX; x++)
        {
            for (var y = 0; y < sizeY; y++)
            {
                for (var z = 0; z < sizeZ; z++)
                {
                    blockIds[x, y, z] = reader.ReadInt32();
                }
            }
        }

        return new ChunkSaveData
        {
            BlockIds = blockIds,
            SurfaceHeights = surfaceHeights
        };
    }

    private static void ValidateDimensions(int sizeX, int sizeY, int sizeZ, string filePath)
    {
        const long maximumBlockCount = 100_000_000;
        var blockCount = (long)sizeX * sizeY * sizeZ;
        if (sizeX <= 0 || sizeY <= 0 || sizeZ <= 0 || blockCount > maximumBlockCount)
        {
            throw new InvalidDataException($"Chunk save '{filePath}' has invalid dimensions {sizeX}x{sizeY}x{sizeZ}.");
        }
    }
}
