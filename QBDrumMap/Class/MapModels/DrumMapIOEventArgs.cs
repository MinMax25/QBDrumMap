

namespace QBDrumMap.Class.MapModels;

public class DrumMapIOEventArgs
    : EventArgs
{
    public DrumMapIOEventArgs(bool isSuccessed, Exception ex = null)
    {
        IsSuccessed = isSuccessed;
        Exception = ex;
    }

    public bool IsSuccessed { get; set; }

    public Exception Exception { get; set; }
}
