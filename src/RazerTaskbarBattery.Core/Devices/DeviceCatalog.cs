using System.Globalization;
using System.Text.Json;
using RazerTaskbarBattery.Core.Models;

namespace RazerTaskbarBattery.Core.Devices;

/// <summary>One USB product ID of a device: many Razer devices use one ID on the cable and another on the receiver.</summary>
/// <param name="TransactionId">Transaction ID the device expects in every request.</param>
/// <param name="ReadDelayMs">Pause between sending a request and reading the answer.</param>
/// <param name="Interface">USB interface (MI_xx) to use, or null to accept any collection with a 91-byte feature report.</param>
public sealed record RazerProduct(ushort ProductId, ConnectionType Connection, byte TransactionId, int ReadDelayMs, int? Interface);

/// <param name="Label">Short name shown on the taskbar, e.g. "Naga".</param>
/// <param name="Verified">True only if someone has tested this app with the real device.</param>
/// <param name="ReportsCharging">False for devices with replaceable batteries.</param>
public sealed record RazerDeviceModel(
    string Name, string Label, string Kind, bool Verified, bool ReportsCharging, IReadOnlyList<RazerProduct> Products);

/// <summary>
/// The device map. Built-in entries come from the embedded devices.json; an optional user file with
/// the same format can add devices or replace built-in ones (matched by USB product ID).
/// </summary>
public sealed class DeviceCatalog
{
    private readonly Dictionary<ushort, (RazerDeviceModel Model, RazerProduct Product)> _byPid = [];
    private readonly List<RazerDeviceModel> _models = [];

    public IReadOnlyList<RazerDeviceModel> Models => _models;

    public bool TryFind(ushort productId, out RazerDeviceModel model, out RazerProduct product)
    {
        bool found = _byPid.TryGetValue(productId, out var entry);
        (model, product) = entry;
        return found;
    }

    /// <summary>Loads the built-in map plus, if it exists, the user file. A broken user file is reported and ignored.</summary>
    public static DeviceCatalog Load(string? userFile = null, Action<string>? onError = null)
    {
        var catalog = new DeviceCatalog();
        using (var stream = typeof(DeviceCatalog).Assembly.GetManifestResourceStream("devices.json")
            ?? throw new InvalidOperationException("Embedded devices.json is missing."))
        using (var reader = new StreamReader(stream))
        {
            catalog.Add(Parse(reader.ReadToEnd()));
        }

        if (userFile is not null && File.Exists(userFile))
        {
            try { catalog.Add(Parse(File.ReadAllText(userFile))); }
            catch (Exception ex) { onError?.Invoke($"Ignoring {userFile}: {ex.Message}"); }
        }
        return catalog;
    }

    private void Add(IEnumerable<RazerDeviceModel> models)
    {
        foreach (var model in models)
        {
            foreach (var product in model.Products)
            {
                if (_byPid.TryGetValue(product.ProductId, out var replaced)) _models.Remove(replaced.Model);
                _byPid[product.ProductId] = (model, product);
            }
            _models.Add(model);
        }
    }

    /// <summary>Parses and fully validates a device file; throws <see cref="FormatException"/> before anything is applied.</summary>
    public static IReadOnlyList<RazerDeviceModel> Parse(string json)
    {
        FileDto? file;
        try { file = JsonSerializer.Deserialize<FileDto>(json, JsonOptions); }
        catch (JsonException ex) { throw new FormatException(ex.Message, ex); }

        var seen = new HashSet<ushort>();
        var result = new List<RazerDeviceModel>();
        foreach (var d in file?.Devices ?? throw new FormatException("\"devices\" is missing."))
        {
            if (string.IsNullOrWhiteSpace(d.Name)) throw new FormatException("A device has no name.");
            if (d.Products is not { Count: > 0 }) throw new FormatException($"{d.Name}: no products.");

            var products = new List<RazerProduct>();
            foreach (var p in d.Products)
            {
                ushort pid = (ushort)ParseHex(p.Pid, ushort.MaxValue, $"{d.Name}: pid");
                if (!seen.Add(pid)) throw new FormatException($"{d.Name}: pid 0x{pid:X4} is listed twice.");
                if (!Enum.TryParse<ConnectionType>(p.Connection, ignoreCase: true, out var connection)
                    || connection is not (ConnectionType.Wired or ConnectionType.Wireless24GHz or ConnectionType.Unknown))
                    throw new FormatException($"{d.Name}: connection must be Wired, Wireless24GHz or Unknown.");
                if (p.ReadDelayMs is < 0 or > 1000) throw new FormatException($"{d.Name}: readDelayMs must be 0-1000.");
                products.Add(new(pid, connection, (byte)ParseHex(p.TransactionId, byte.MaxValue, $"{d.Name}: transactionId"), p.ReadDelayMs, p.Interface));
            }
            result.Add(new(d.Name, string.IsNullOrWhiteSpace(d.Label) ? d.Name : d.Label, d.Kind ?? "device", d.Verified, d.ReportsCharging ?? true, products));
        }
        return result;
    }

    private static int ParseHex(string? text, int max, string what)
    {
        var digits = text?.StartsWith("0x", StringComparison.OrdinalIgnoreCase) == true ? text[2..] : text;
        if (!int.TryParse(digits, NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out int value) || value < 0 || value > max)
            throw new FormatException($"{what} is not a valid hex number: \"{text}\".");
        return value;
    }

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    private sealed record FileDto(List<DeviceDto>? Devices);
    private sealed record DeviceDto(string? Name, string? Label, string? Kind, bool Verified, bool? ReportsCharging, List<ProductDto>? Products);
    private sealed record ProductDto(string? Pid, string? Connection, string? TransactionId, int ReadDelayMs = 31, int? Interface = null);
}
