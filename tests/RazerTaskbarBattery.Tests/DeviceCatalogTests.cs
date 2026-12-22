using System.IO;
using RazerTaskbarBattery.Core.Devices;
using RazerTaskbarBattery.Core.Models;
using Xunit;

namespace RazerTaskbarBattery.Tests;

public class DeviceCatalogTests
{
    private static string Device(string name, string pid, string connection = "Wired", string tid = "0x1F") =>
        $$"""{"devices":[{"name":"{{name}}","products":[{"pid":"{{pid}}","connection":"{{connection}}","transactionId":"{{tid}}"}]}]}""";

    [Fact]
    public void Built_in_map_is_valid_and_contains_the_verified_device()
    {
        var catalog = DeviceCatalog.Load();
        Assert.True(catalog.Models.Count > 40);
        Assert.True(catalog.TryFind(0x00E8, out var model, out var product));
        Assert.Equal("Naga V3 Pro", model.Name);
        Assert.True(model.Verified);
        Assert.Equal((ConnectionType.Wireless24GHz, (byte)0x1F, 3), (product.Connection, product.TransactionId, product.Interface));
    }

    // Regression: leaving it out silently switched the charging status off.
    [Theory]
    [InlineData("", true)]
    [InlineData("\"reportsCharging\":false,", false)]
    public void Charging_is_asked_for_unless_switched_off(string field, bool expected)
    {
        var model = Assert.Single(DeviceCatalog.Parse(Device("X", "0x0001").Replace("\"products\"", field + "\"products\"")));
        Assert.Equal(expected, model.ReportsCharging);
    }

    [Fact]
    public void Unknown_product_is_not_found() => Assert.False(DeviceCatalog.Load().TryFind(0xFFFF, out _, out _));

    [Theory]
    [InlineData("nope", "Wired", "0x1F")]
    [InlineData("0x12345", "Wired", "0x1F")]
    [InlineData("0x0001", "Bluetooth", "0x1F")]
    [InlineData("0x0001", "Wired", "0x1FF")]
    public void Bad_entries_are_rejected(string pid, string connection, string tid) =>
        Assert.Throws<FormatException>(() => DeviceCatalog.Parse(Device("X", pid, connection, tid)));

    [Fact]
    public void User_file_can_add_and_replace_and_a_broken_one_is_ignored()
    {
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, Device("Mine", "0x00E8", tid: "0x3F"));
            var catalog = DeviceCatalog.Load(file);
            Assert.True(catalog.TryFind(0x00E8, out var model, out var product));
            Assert.Equal(("Mine", (byte)0x3F), (model.Name, product.TransactionId));

            File.WriteAllText(file, "{ broken");
            string? error = null;
            Assert.True(DeviceCatalog.Load(file, e => error = e).TryFind(0x00E8, out model, out _));
            Assert.Equal("Naga V3 Pro", model.Name);
            Assert.NotNull(error);
        }
        finally { File.Delete(file); }
    }
}