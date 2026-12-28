namespace AgyPet.Native;

// Whether any app is using a camera right now.
public static class CameraActivity
{
    public static bool IsInUse() => DeviceUse.Users(camera: true).Any();

    public static bool IsActive(object? start, object? stop) => DeviceUse.IsActive(start, stop);
}
