using System.Runtime.InteropServices;

namespace VoiceSyncX.Core.Hardware;

public sealed record GpuAdapter(string Name, uint VendorId, ulong DedicatedVideoMemory, bool IsSoftware)
{
    public double DedicatedGiB => DedicatedVideoMemory / (double)(1UL << 30);

    public string Vendor => VendorId switch
    {
        0x1002 or 0x1022 => "AMD",
        0x10DE => "NVIDIA",
        0x8086 => "Intel",
        0x1414 => "Microsoft",
        0x5143 => "Qualcomm",
        _ => $"0x{VendorId:X4}",
    };

    public override string ToString() => $"{Name} ({DedicatedGiB:0.#} GB)";
}

/// <summary>Enumerates GPUs through DXGI (works for AMD, NVIDIA and Intel without vendor SDKs).</summary>
public static unsafe class GpuInfo
{
    private static readonly Guid IID_IDXGIFactory1 = new("770aae78-f26f-4dba-a829-253c83d1b387");

    [DllImport("dxgi.dll", ExactSpelling = true)]
    private static extern int CreateDXGIFactory1(in Guid riid, out IntPtr factory);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct DXGI_ADAPTER_DESC1
    {
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        public string Description;
        public uint VendorId;
        public uint DeviceId;
        public uint SubSysId;
        public uint Revision;
        public nuint DedicatedVideoMemory;
        public nuint DedicatedSystemMemory;
        public nuint SharedSystemMemory;
        public long AdapterLuid;
        public uint Flags;
    }

    private const uint DXGI_ADAPTER_FLAG_SOFTWARE = 2;
    private const int DXGI_ERROR_NOT_FOUND = unchecked((int)0x887A0002);

    public static IReadOnlyList<GpuAdapter> GetAdapters()
    {
        var result = new List<GpuAdapter>();
        try
        {
            if (CreateDXGIFactory1(IID_IDXGIFactory1, out var factory) < 0 || factory == IntPtr.Zero) return result;
            try
            {
                var fvtbl = *(IntPtr**)factory;
                // IDXGIFactory1::EnumAdapters1 is vtable slot 12.
                var enumAdapters1 = (delegate* unmanaged[Stdcall]<IntPtr, uint, IntPtr*, int>)fvtbl[12];
                for (uint i = 0; ; i++)
                {
                    IntPtr adapter;
                    int hr = enumAdapters1(factory, i, &adapter);
                    if (hr == DXGI_ERROR_NOT_FOUND || hr < 0) break;
                    try
                    {
                        var avtbl = *(IntPtr**)adapter;
                        // IDXGIAdapter1::GetDesc1 is vtable slot 10.
                        var getDesc1 = (delegate* unmanaged[Stdcall]<IntPtr, IntPtr, int>)avtbl[10];
                        int size = Marshal.SizeOf<DXGI_ADAPTER_DESC1>();
                        var mem = Marshal.AllocHGlobal(size);
                        try
                        {
                            if (getDesc1(adapter, mem) >= 0)
                            {
                                var d = Marshal.PtrToStructure<DXGI_ADAPTER_DESC1>(mem);
                                result.Add(new GpuAdapter(d.Description.Trim(), d.VendorId, d.DedicatedVideoMemory, (d.Flags & DXGI_ADAPTER_FLAG_SOFTWARE) != 0));
                            }
                        }
                        finally
                        {
                            Marshal.FreeHGlobal(mem);
                        }
                    }
                    finally
                    {
                        Marshal.Release(adapter);
                    }
                }
            }
            finally
            {
                Marshal.Release(factory);
            }
        }
        catch (Exception ex)
        {
            Log.Warn($"GPU enumeration failed: {ex.Message}");
        }
        return result;
    }

    /// <summary>The hardware GPU with the most dedicated memory, if any.</summary>
    public static GpuAdapter? Primary() =>
        GetAdapters().Where(a => !a.IsSoftware).OrderByDescending(a => a.DedicatedVideoMemory).FirstOrDefault();

    /// <summary>True if a Vulkan loader is installed (shipped with AMD, NVIDIA and Intel drivers).</summary>
    public static bool IsVulkanAvailable()
    {
        if (NativeLibrary.TryLoad("vulkan-1.dll", out var handle))
        {
            NativeLibrary.Free(handle);
            return true;
        }
        return false;
    }
}
