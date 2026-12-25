using Avalonia.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using QRCoder;

namespace FolderUp.App.ViewModels;

/// <summary>
/// Represents a cryptocurrency donation option with an in-memory scannable QR code bitmap.
/// </summary>
public sealed partial class DonationOptionViewModel : ObservableObject, IDisposable
{
    private const string DefaultCopyLabel = "Copy Address";

    public DonationOptionViewModel(string assetName, string symbol, string network, string address)
    {
        AssetName = assetName;
        Symbol = symbol;
        Network = network;
        Address = address;
        QrBitmap = GenerateQrBitmap(address);
    }

    public string AssetName { get; }
    public string Symbol { get; }
    public string Network { get; }
    public string Address { get; }
    public Bitmap? QrBitmap { get; private set; }

    [ObservableProperty]
    private string _copyButtonText = DefaultCopyLabel;

    public async Task MarkCopiedAsync()
    {
        CopyButtonText = "Copied ✓";
        await Task.Delay(1800);
        CopyButtonText = DefaultCopyLabel;
    }

    public void Dispose()
    {
        QrBitmap?.Dispose();
        QrBitmap = null;
    }

    private static Bitmap? GenerateQrBitmap(string payload)
    {
        if (string.IsNullOrWhiteSpace(payload))
        {
            return null;
        }

        try
        {
            using var generator = new QRCodeGenerator();
            using QRCodeData data = generator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
            var qrCode = new PngByteQRCode(data);
            byte[] pngBytes = qrCode.GetGraphic(8);
            using var stream = new MemoryStream(pngBytes);
            return new Bitmap(stream);
        }
        catch
        {
            return null;
        }
    }
}
