public static class LegacyCaller
{
    // Compiled against the original real DLL exporting void SetFromCam(bool).
    public static void Switch(VisionControl.VisionControl control, bool value)
    {
        control.SetFromCam(value);
    }
}
