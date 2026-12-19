namespace OrgPlusChartReader;

/// <summary>
/// Marks a box that shows a picture instead of its text template (0x0087). Its 2-byte payload is leftover data.
/// </summary>
public partial class PictureBoxRecord : OrganizationChartRecord
{
    internal PictureBoxRecord(OrganizationChartRecordId id, ArraySegment<byte> payload) : base(id, payload)
    {
    }
}
