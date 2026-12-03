using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.Reflection;
using System.Text;

namespace Plugin.Maui.NTokenizers.Internal;

/// <summary>
/// Resolves registered Windows font resources to the <c>file-uri#family</c> syntax
/// Win2D uses to create a DirectWrite custom font collection (dotnet/maui#9252).
/// MAUI Graphics does not do this resolution for <c>Microsoft.Maui.Graphics.Font</c>,
/// so the family name is read from the font file's OpenType name table here.
/// </summary>
internal static class WindowsFontLoader
{
    private const string MsAppxRootPrefix = "ms-appx:///";
    private const string MsAppxSchemePrefix = "ms-appx://";
    private const string MsAppDataPrefix = "ms-appdata://";

    // Successful resolutions only: a transient miss (font resource not ready yet) is
    // retried on the next layout pass.
    private static readonly ConcurrentDictionary<string, string> _familyByName = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Resolves <paramref name="resource"/> (the <c>IFontRegistrar.GetFont</c> result,
    /// or null when the name is not app-registered) and <paramref name="originalName"/>
    /// (the alias or family the caller set) to a DirectWrite family name on Windows.
    /// Returns null off-Windows and when nothing could be resolved, in which case the
    /// caller keeps its existing fallback.
    /// </summary>
    public static string? Resolve(string? resource, string originalName)
    {
        if (!OperatingSystem.IsWindows() || string.IsNullOrWhiteSpace(originalName))
        {
            return null;
        }

        if (_familyByName.TryGetValue(originalName, out var cached))
        {
            return cached;
        }

        var family = ResolveCore(resource, originalName);
        if (!string.IsNullOrWhiteSpace(family))
        {
            _familyByName[originalName] = family;
        }
        return family;
    }

    private static string? ResolveCore(string? resource, string originalName)
    {
        var file = resource is not null
            ? TryMaterializeResource(resource)
            : FindFontFile(originalName);

        if (file is null || !File.Exists(file))
        {
            return null;
        }

        var family = ReadFamilyName(file);
        if (string.IsNullOrWhiteSpace(family))
        {
            return null;
        }

        var fontUri = new Uri(Path.GetFullPath(file)).AbsoluteUri;
        return $"{fontUri}#{family}";
    }

    /// <summary>Maps a MAUI font resource string to a local file path (or null).</summary>
    private static string? TryMaterializeResource(string resource)
    {
        if (resource.StartsWith(MsAppxRootPrefix, StringComparison.OrdinalIgnoreCase))
        {
            // Native (loose) font: the path is relative to the app directory.
            return ToAppDirectoryPath(resource[MsAppxRootPrefix.Length..]);
        }

        if (resource.StartsWith(MsAppxSchemePrefix, StringComparison.OrdinalIgnoreCase))
        {
            // An absolute local path behind the scheme (ms-appx://C:/...).
            var path = resource[MsAppxSchemePrefix.Length..];
            return Path.IsPathRooted(path) ? Path.GetFullPath(path) : ToAppDirectoryPath(path);
        }

        if (resource.StartsWith(MsAppDataPrefix, StringComparison.OrdinalIgnoreCase))
        {
            // Materialized embedded font under the app data folder.
            var relative = resource[MsAppDataPrefix.Length..].Replace('/', Path.DirectorySeparatorChar);
            foreach (var root in new[]
            {
                Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), Assembly.GetEntryAssembly()?.GetName().Name ?? string.Empty),
                AppContext.BaseDirectory,
            })
            {
                var path = Path.GetFullPath(Path.Combine(root, relative));
                if (File.Exists(path))
                {
                    return path;
                }
            }
            return null;
        }

        // A plain local path (absolute or app-directory-relative).
        return Path.IsPathRooted(resource) ? Path.GetFullPath(resource) : ToAppDirectoryPath(resource);
    }

    private static string ToAppDirectoryPath(string relative)
    {
        return Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, relative.Replace('/', Path.DirectorySeparatorChar)));
    }

    /// <summary>Finds a loose font file for a name (alias, family, or filename).</summary>
    private static string? FindFontFile(string name)
    {
        if (Path.IsPathRooted(name))
        {
            return File.Exists(name) ? Path.GetFullPath(name) : null;
        }

        var candidates = name.EndsWith(".ttf", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".otf", StringComparison.OrdinalIgnoreCase)
            ? new[] { name }
            : new[] { name + ".ttf", name + ".otf" };

        foreach (var root in new[]
        {
            AppContext.BaseDirectory,
            Path.Combine(AppContext.BaseDirectory, "Assets", "Fonts"),
            Path.Combine(AppContext.BaseDirectory, "Fonts"),
        })
        {
            foreach (var candidate in candidates)
            {
                var path = Path.GetFullPath(Path.Combine(root, candidate));
                if (File.Exists(path))
                {
                    return path;
                }
            }
        }
        return null;
    }

    /// <summary>
    /// Reads the family name from the font file's OpenType <c>name</c> table: the
    /// typographic family (nameID 16) when present, else the family (nameID 1);
    /// Windows (platform 3, UTF-16) records first, then Mac (platform 1).
    /// </summary>
    private static string? ReadFamilyName(string file)
    {
        try
        {
            using var stream = File.OpenRead(file);
            using var reader = new BinaryReader(stream);

            R32(reader); // sfnt version (0x00010000, 'true', 'OTTO', ...)
            var tableCount = R16(reader);
            R16(reader); // searchRange
            R16(reader); // entrySelector
            R16(reader); // rangeShift

            var nameTableOffset = 0u;
            var hasNameTable = false;
            for (var i = 0; i < tableCount; i++)
            {
                var tag = R32(reader);
                R32(reader); // checkSum
                var offset = R32(reader);
                R32(reader); // length
                if (tag == 0x6E616D65) // 'name'
                {
                    nameTableOffset = offset;
                    hasNameTable = true;
                    break;
                }
            }

            if (!hasNameTable)
            {
                return null;
            }

            stream.Seek(nameTableOffset, SeekOrigin.Begin);
            R16(reader); // format
            var recordCount = R16(reader);
            var stringOffset = R16(reader);

            var records = new (ushort PlatformId, ushort EncodingId, ushort LanguageId, ushort NameId, ushort Length, ushort Offset)[recordCount];
            for (var i = 0; i < recordCount; i++)
            {
                records[i] = (R16(reader), R16(reader), R16(reader), R16(reader), R16(reader), R16(reader));
            }

            return ReadName(16, 3) ?? ReadName(1, 3) ?? ReadName(16, 1) ?? ReadName(1, 1)
                ?? ReadName(16, null) ?? ReadName(1, null);

            string? ReadName(ushort nameId, byte? platform)
            {
                (ushort PlatformId, ushort EncodingId, ushort LanguageId, ushort NameId, ushort Length, ushort Offset)? best = null;
                foreach (var record in records)
                {
                    if (record.NameId != nameId || (platform is not null && record.PlatformId != platform))
                    {
                        continue;
                    }

                    // Prefer English (US) 0x0409, then the better-known platform.
                    if (best is null
                        || (record.LanguageId == 0x0409 && best.Value.LanguageId != 0x0409)
                        || (record.LanguageId != 0x0409 && best.Value.LanguageId != 0x0409 && PlatformRank(record.PlatformId) < PlatformRank(best.Value.PlatformId)))
                    {
                        best = record;
                    }
                }

                if (best is null)
                {
                    return null;
                }

                stream.Seek(nameTableOffset + stringOffset + best.Value.Offset, SeekOrigin.Begin);
                var bytes = reader.ReadBytes(best.Value.Length);
                if (bytes.Length != best.Value.Length)
                {
                    return null;
                }

                if (best.Value.PlatformId is 0 or 3)
                {
                    // UTF-16, big-endian on disk.
                    if (bytes.Length % 2 != 0)
                    {
                        return null;
                    }

                    var chars = new char[bytes.Length / 2];
                    for (var i = 0; i < chars.Length; i++)
                    {
                        chars[i] = (char)((bytes[2 * i] << 8) | bytes[2 * i + 1]);
                    }

                    var text = new string(chars);
                    return string.IsNullOrWhiteSpace(text) ? null : text;
                }

                // Platform 1 (Mac Roman) and friends: single-byte, Latin-1 compatible.
                var latin = Encoding.Latin1.GetString(bytes);
                return string.IsNullOrWhiteSpace(latin) ? null : latin;
            }
        }
        catch
        {
            // A corrupt or unsupported font file must not take the layout down.
            return null;
        }
    }

    private static int PlatformRank(ushort platformId) => platformId switch
    {
        3 => 0,
        1 => 1,
        0 => 2,
        _ => 3,
    };

    // OpenType fields are big-endian; BinaryReader on a FileStream is little-endian.
    private static ushort R16(BinaryReader reader) => BinaryPrimitives.ReverseEndianness(reader.ReadUInt16());
    private static uint R32(BinaryReader reader) => BinaryPrimitives.ReverseEndianness(reader.ReadUInt32());
}
