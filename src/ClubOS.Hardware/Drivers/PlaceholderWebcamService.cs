using ClubOS.Core.Interfaces;

namespace ClubOS.Hardware.Drivers;

public sealed class PlaceholderWebcamService : IWebcamService
{
    public Task<IReadOnlyList<CameraInfo>> GetAvailableCamerasAsync(CancellationToken cancellationToken = default)
    {
        IReadOnlyList<CameraInfo> list = Array.Empty<CameraInfo>();
        return Task.FromResult(list);
    }

    public Task<byte[]?> CaptureJpegAsync(string cameraDeviceId, CancellationToken cancellationToken = default)
    {
        return Task.FromResult<byte[]?>(null);
    }
}
