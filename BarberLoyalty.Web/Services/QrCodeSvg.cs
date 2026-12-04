using QRCoder;

namespace BarberLoyalty.Web.Services;

public static class QrCodeSvg
{
    // Returns an <svg> element that scales to the width of its container.
    public static string Render(string text)
    {
        using var data = QRCodeGenerator.GenerateQrCode(text, QRCodeGenerator.ECCLevel.Q);
        using var code = new SvgQRCode(data);

        return code.GetGraphic(
            pixelsPerModule: 10,
            darkColorHex: "#000000",
            lightColorHex: "#ffffff",
            drawQuietZones: true,
            sizingMode: SvgQRCode.SizingMode.ViewBoxAttribute);
    }
}
