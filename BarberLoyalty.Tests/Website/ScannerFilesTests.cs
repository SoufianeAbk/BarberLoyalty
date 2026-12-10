using System.Security.Cryptography;

namespace BarberLoyalty.Tests.Website;

public class ScannerFilesTests
{
    // The script names the exact WebAssembly file it belongs to. Fails when one of the two is
    // updated without the other: run "npm run vendor" in BarberLoyalty.Web.
    [Fact]
    public void WebAssembly_file_belongs_to_the_scanner_script()
    {
        var script = File.ReadAllText(Path.Combine(TestPaths.WebRoot, "lib", "barcode-detector", "ponyfill.js"));
        var wasm = File.ReadAllBytes(Path.Combine(TestPaths.WebRoot, "lib", "zxing-wasm", "zxing_reader.wasm"));

        Assert.Contains(Convert.ToHexStringLower(SHA256.HashData(wasm)), script);
    }
}
