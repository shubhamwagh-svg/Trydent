namespace AssetTrackingRfid
{
    public interface IScannableFragment
    {
        void scan();
        void OnBarcodeScanned(string barcode);
    }
}
