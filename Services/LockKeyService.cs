using System.Runtime.InteropServices;
using System.Windows.Threading;

namespace FreeIsland.Services;

/// <summary>
/// Monitors Caps Lock and Num Lock toggle states without installing a global keyboard hook.
/// </summary>
public sealed class LockKeyService : ILockKeyMonitor
{
    private const int VkCapital = 0x14;
    private const int VkNumLock = 0x90;

    [DllImport("user32.dll")]
    private static extern short GetKeyState(int nVirtKey);

    private readonly DispatcherTimer _pollTimer;
    private bool _capsOn;
    private bool _numOn;

    public event Action<string, bool>? LockKeyChanged;

    public LockKeyService()
    {
        _pollTimer = new DispatcherTimer(DispatcherPriority.Background)
        {
            Interval = TimeSpan.FromMilliseconds(150)
        };
        _pollTimer.Tick += (_, _) => CheckKeys();
    }

    public void Initialize()
    {
        _capsOn = IsKeyToggled(VkCapital);
        _numOn = IsKeyToggled(VkNumLock);
        _pollTimer.Start();
    }

    private void CheckKeys()
    {
        bool capsNow = IsKeyToggled(VkCapital);
        if (capsNow != _capsOn)
        {
            _capsOn = capsNow;
            LockKeyChanged?.Invoke("Caps", capsNow);
        }

        bool numNow = IsKeyToggled(VkNumLock);
        if (numNow != _numOn)
        {
            _numOn = numNow;
            LockKeyChanged?.Invoke("Num", numNow);
        }
    }

    private static bool IsKeyToggled(int vk) => (GetKeyState(vk) & 0x0001) != 0;

    public void Dispose()
    {
        _pollTimer.Stop();
    }
}
