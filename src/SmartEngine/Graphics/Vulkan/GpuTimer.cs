using System.Text;
using Silk.NET.Vulkan;

namespace SmartEngine.Graphics.Vulkan;

/// <summary>
/// How long the GPU spends on each part of a frame: timestamps written between the parts as they
/// are recorded, read back when that frame's slot comes round again (its work is finished by then),
/// and averaged. A part is named by the mark at its end; the first mark of a frame only starts it.
/// </summary>
public sealed unsafe class GpuTimer : IDisposable
{
    private const int MostMarks = 48;

    private readonly VulkanContext _ctx;
    private readonly QueryPool _pool;
    private readonly double _nanosecondsPerTick;
    private readonly string[][] _names = new string[FrameLoop.SlotCount][];
    private readonly int[] _count = new int[FrameLoop.SlotCount];
    private readonly Dictionary<string, (double Total, int Frames)> _parts = new();
    private readonly List<string> _order = [];
    private int _slot = -1;
    private double _frameTotal;
    private int _frames;

    public GpuTimer(VulkanContext ctx)
    {
        _ctx = ctx;
        ctx.Vk.GetPhysicalDeviceProperties(ctx.PhysicalDevice, out PhysicalDeviceProperties properties);
        _nanosecondsPerTick = properties.Limits.TimestampPeriod;
        QueryPoolCreateInfo info = new()
        {
            SType = StructureType.QueryPoolCreateInfo,
            QueryType = QueryType.Timestamp,
            QueryCount = (uint)(MostMarks * FrameLoop.SlotCount),
        };
        ctx.Vk.CreateQueryPool(ctx.Device, &info, null, out _pool).Check();
        for (int slot = 0; slot < _names.Length; slot++)
        {
            _names[slot] = new string[MostMarks];
        }
    }

    /// <summary>Starts a frame's timing: reads what the slot's last frame took, and marks the start.</summary>
    public void Begin(CommandBuffer cmd, int slot)
    {
        Collect(slot);
        _slot = slot;
        _ctx.Vk.CmdResetQueryPool(cmd, _pool, (uint)(slot * MostMarks), MostMarks);
        _count[slot] = 0;
        Mark(cmd, "start");
    }

    /// <summary>Marks the end of a part of the frame.</summary>
    public void Mark(CommandBuffer cmd, string part)
    {
        if (_slot < 0 || _count[_slot] >= MostMarks)
        {
            return;
        }

        int at = _count[_slot]++;
        _names[_slot][at] = part;
        _ctx.Vk.CmdWriteTimestamp(cmd, PipelineStageFlags.BottomOfPipeBit, _pool, (uint)(_slot * MostMarks + at));
    }

    private void Collect(int slot)
    {
        int count = _count[slot];
        if (count < 2)
        {
            return;
        }

        Span<ulong> ticks = stackalloc ulong[count];
        fixed (ulong* first = ticks)
        {
            Result result = _ctx.Vk.GetQueryPoolResults(
                _ctx.Device, _pool, (uint)(slot * MostMarks), (uint)count, (nuint)(count * sizeof(ulong)), first, sizeof(ulong),
                QueryResultFlags.Result64Bit);
            if (result != Result.Success)
            {
                return;
            }
        }

        for (int n = 1; n < count; n++)
        {
            string name = _names[slot][n];
            double ms = (ticks[n] - ticks[n - 1]) * _nanosecondsPerTick * 1e-6;
            if (!_parts.TryGetValue(name, out (double Total, int Frames) part))
            {
                _order.Add(name);
            }

            _parts[name] = (part.Total + ms, part.Frames + 1);
        }

        _frameTotal += (ticks[count - 1] - ticks[0]) * _nanosecondsPerTick * 1e-6;
        _frames++;
    }

    /// <summary>The average time of each part since the last report, and of the whole, in milliseconds; then starts again.</summary>
    public string Report()
    {
        if (_frames == 0)
        {
            return "no frames timed";
        }

        var text = new StringBuilder();
        text.Append($"GPU {_frameTotal / _frames:0.00} ms a frame over {_frames} frames:");
        foreach (string name in _order)
        {
            (double total, int frames) = _parts[name];
            text.Append($"  {name} {total / frames:0.00}");
        }

        _parts.Clear();
        _order.Clear();
        _frameTotal = 0;
        _frames = 0;
        return text.ToString();
    }

    public void Dispose() => _ctx.Vk.DestroyQueryPool(_ctx.Device, _pool, null);
}
