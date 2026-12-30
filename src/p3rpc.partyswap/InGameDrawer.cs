using System.Runtime.InteropServices;
using System.Text;

namespace p3rpc.partyswap;

/// <summary>A finished picture to lay over the game: premultiplied BGRA, placed in frame pixels.</summary>
public sealed class Layer { public required uint[] Pixels; public int W, H, X, Y, ShowW, ShowH; public long Version; }

/// <summary>
/// Draws one picture onto the game's own DirectX 12 frame just before it is shown. Uses the game's command queue, so the
/// graphics card finishes the game's frame first, then ours, then shows it. Holds on to none of the game's frame buffers.
/// </summary>
public sealed unsafe class InGameDrawer
{
    public const int TexW = 1920, TexH = 1200; private const int Pitch = TexW * 4, Slots = 4;
    private sealed class Slot { public nint Allocator, List, Upload, Texture; public byte* Mapped; public ulong Fence; public long Version = -1; public bool Readable; }

    private readonly Slot[] _slots = new Slot[Slots];
    private nint _device, _queue, _root, _pso, _rtvHeap, _srvHeap, _fence, _event; private nuint _rtv, _srv; private ulong _srvGpu, _fenceValue;
    private uint _srvStep, _format; private int _next;

    public static bool Supports(uint format) => format is 87 or 28;                  // B8G8R8A8 or R8G8B8A8

    private static nint V(nint o, int i) => PresentHook.Slot(o, i);
    private static void Ok(int hr, string what) { if (hr < 0) throw new Exception($"{what} failed (0x{hr:X8})"); }

    public InGameDrawer(nint device, nint queue, uint format)
    {
        _device = device; _queue = queue; _format = format;
        PresentHook.AddRef(device); PresentHook.AddRef(queue);
        MakePipeline();
        _rtvHeap = Heap(2, 1, 0); _srvHeap = Heap(0, Slots, 1);
        nuint h; ((delegate* unmanaged[Stdcall]<nint, nuint*, nuint*>)V(_rtvHeap, 9))(_rtvHeap, &h); _rtv = h;
        ((delegate* unmanaged[Stdcall]<nint, nuint*, nuint*>)V(_srvHeap, 9))(_srvHeap, &h); _srv = h;
        ulong g; ((delegate* unmanaged[Stdcall]<nint, ulong*, ulong*>)V(_srvHeap, 10))(_srvHeap, &g); _srvGpu = g;
        _srvStep = ((delegate* unmanaged[Stdcall]<nint, int, uint>)V(device, 15))(device, 0);
        Guid id = IidFence; nint o = 0;
        Ok(((delegate* unmanaged[Stdcall]<nint, ulong, uint, Guid*, nint*, int>)V(device, 36))(device, 0, 0, &id, &o), "CreateFence"); _fence = o;
        _event = CreateEventW(0, 0, 0, 0);
        for (int i = 0; i < Slots; i++) _slots[i] = MakeSlot(i);
    }

    /// <summary>Records and submits one overlay draw. Returns false when it had to skip this frame.</summary>
    public bool Draw(nint chain3, Layer layer, int frameW, int frameH)
    {
        if (layer.W > TexW || layer.H > TexH) return false;
        var s = _slots[_next];
        if (((delegate* unmanaged[Stdcall]<nint, ulong>)V(_fence, 8))(_fence) < s.Fence)
        {
            Ok(((delegate* unmanaged[Stdcall]<nint, ulong, nint, int>)V(_fence, 9))(_fence, s.Fence, _event), "SetEventOnCompletion");
            if (WaitForSingleObject(_event, 40) != 0) return false;
            if (((delegate* unmanaged[Stdcall]<nint, ulong>)V(_fence, 8))(_fence) < s.Fence) return false;     // a late signal for another slot
        }
        _next = (_next + 1) % Slots;

        uint index = ((delegate* unmanaged[Stdcall]<nint, uint>)V(chain3, 36))(chain3); Guid rid = IidResource; nint buffer = 0;
        Ok(((delegate* unmanaged[Stdcall]<nint, uint, Guid*, nint*, int>)V(chain3, 9))(chain3, index, &rid, &buffer), "GetBuffer");
        try
        {
            nint list = s.List;
            Ok(((delegate* unmanaged[Stdcall]<nint, int>)V(s.Allocator, 8))(s.Allocator), "allocator Reset");
            Ok(((delegate* unmanaged[Stdcall]<nint, nint, nint, int>)V(list, 10))(list, s.Allocator, _pso), "list Reset");
            if (s.Version != layer.Version)
            {
                fixed (uint* src = layer.Pixels) for (int y = 0; y < layer.H; y++) Buffer.MemoryCopy(src + y * layer.W, s.Mapped + y * Pitch, Pitch, layer.W * 4);
                if (s.Readable) Barrier(list, s.Texture, 0x80, 0x400);
                var dst = new CopyPlace { Resource = s.Texture, Type = 0 };
                var from = new CopyPlace { Resource = s.Upload, Type = 1, Format = 87, W = TexW, H = TexH, D = 1, RowPitch = Pitch };
                var box = stackalloc uint[] { 0, 0, 0, (uint)layer.W, (uint)layer.H, 1 };
                ((delegate* unmanaged[Stdcall]<nint, CopyPlace*, uint, uint, uint, CopyPlace*, uint*, void>)V(list, 16))(list, &dst, 0, 0, 0, &from, box);
                Barrier(list, s.Texture, 0x400, 0x80); s.Readable = true; s.Version = layer.Version;
            }
            nuint rtv = _rtv; ((delegate* unmanaged[Stdcall]<nint, nint, nint, nuint, void>)V(_device, 20))(_device, buffer, 0, rtv);
            Barrier(list, buffer, 0, 4);                                            // shown -> drawable
            ((delegate* unmanaged[Stdcall]<nint, uint, nuint*, int, nuint*, void>)V(list, 46))(list, 1, &rtv, 0, null);
            nint heap = _srvHeap; ((delegate* unmanaged[Stdcall]<nint, uint, nint*, void>)V(list, 28))(list, 1, &heap);
            ((delegate* unmanaged[Stdcall]<nint, nint, void>)V(list, 30))(list, _root);
            ((delegate* unmanaged[Stdcall]<nint, uint, ulong, void>)V(list, 32))(list, 0, _srvGpu + (ulong)(Array.IndexOf(_slots, s) * _srvStep));
            var origin = stackalloc int[] { layer.X, layer.Y, layer.W, layer.H, BitConverter.SingleToInt32Bits((float)layer.W / layer.ShowW), BitConverter.SingleToInt32Bits((float)layer.H / layer.ShowH) };
            ((delegate* unmanaged[Stdcall]<nint, uint, uint, void*, uint, void>)V(list, 36))(list, 1, 6, origin, 0);
            var view = stackalloc float[] { 0, 0, frameW, frameH, 0, 1 };
            ((delegate* unmanaged[Stdcall]<nint, uint, float*, void>)V(list, 21))(list, 1, view);
            var clip = stackalloc int[] { Math.Max(0, layer.X), Math.Max(0, layer.Y), Math.Min(frameW, layer.X + layer.ShowW), Math.Min(frameH, layer.Y + layer.ShowH) };
            ((delegate* unmanaged[Stdcall]<nint, uint, int*, void>)V(list, 22))(list, 1, clip);
            ((delegate* unmanaged[Stdcall]<nint, int, void>)V(list, 20))(list, 4);
            if (clip[2] > clip[0] && clip[3] > clip[1]) ((delegate* unmanaged[Stdcall]<nint, uint, uint, uint, uint, void>)V(list, 12))(list, 3, 1, 0, 0);
            Barrier(list, buffer, 4, 0);
            Ok(((delegate* unmanaged[Stdcall]<nint, int>)V(list, 9))(list), "list Close");
            ((delegate* unmanaged[Stdcall]<nint, uint, nint*, void>)V(_queue, 10))(_queue, 1, &list);
            Ok(((delegate* unmanaged[Stdcall]<nint, nint, ulong, int>)V(_queue, 14))(_queue, _fence, ++_fenceValue), "queue Signal");
            s.Fence = _fenceValue;
            return true;
        }
        finally { PresentHook.Release(buffer); }
    }

    private static void Barrier(nint list, nint res, uint before, uint after)
    {
        var b = new BarrierDesc { Resource = res, Sub = 0xFFFFFFFF, Before = before, After = after };
        ((delegate* unmanaged[Stdcall]<nint, uint, BarrierDesc*, void>)V(list, 26))(list, 1, &b);
    }

    private Slot MakeSlot(int i)
    {
        var s = new Slot(); nint o = 0; Guid id = IidAllocator;
        Ok(((delegate* unmanaged[Stdcall]<nint, int, Guid*, nint*, int>)V(_device, 9))(_device, 0, &id, &o), "CreateCommandAllocator"); s.Allocator = o;
        id = IidList;
        Ok(((delegate* unmanaged[Stdcall]<nint, uint, int, nint, nint, Guid*, nint*, int>)V(_device, 12))(_device, 0, 0, s.Allocator, _pso, &id, &o), "CreateCommandList"); s.List = o;
        Ok(((delegate* unmanaged[Stdcall]<nint, int>)V(s.List, 9))(s.List), "first Close");
        s.Upload = Resource(2, new ResDesc { Dimension = 1, Width = Pitch * TexH, Height = 1, Depth = 1, Mips = 1, Samples = 1, Layout = 1 }, 0xAC3);
        s.Texture = Resource(1, new ResDesc { Dimension = 3, Width = TexW, Height = TexH, Depth = 1, Mips = 1, Format = 87, Samples = 1 }, 0x400);
        void* map = null; ulong none = 0;
        Ok(((delegate* unmanaged[Stdcall]<nint, uint, ulong*, void**, int>)V(s.Upload, 8))(s.Upload, 0, &none, &map), "Map"); s.Mapped = (byte*)map;
        ((delegate* unmanaged[Stdcall]<nint, nint, nint, nuint, void>)V(_device, 18))(_device, s.Texture, 0, _srv + (nuint)(i * _srvStep));
        return s;
    }

    private nint Resource(uint heapType, ResDesc d, uint state)
    {
        var heap = stackalloc uint[] { heapType, 0, 0, 1, 1 }; Guid id = IidResource; nint o = 0;
        Ok(((delegate* unmanaged[Stdcall]<nint, uint*, uint, ResDesc*, uint, nint, Guid*, nint*, int>)V(_device, 27))(_device, heap, 0, &d, state, 0, &id, &o), "CreateCommittedResource");
        return o;
    }

    private nint Heap(uint type, uint count, uint flags)
    {
        var d = stackalloc uint[] { type, count, flags, 0 }; Guid id = IidHeap; nint o = 0;
        Ok(((delegate* unmanaged[Stdcall]<nint, uint*, Guid*, nint*, int>)V(_device, 14))(_device, d, &id, &o), "CreateDescriptorHeap"); return o;
    }

    private const string Shader = """
        cbuffer C : register(b0) { int2 origin; int2 size; float2 ratio; };
        Texture2D<float4> pic : register(t0);
        float4 VS(uint i : SV_VertexID) : SV_Position { return float4(i == 1 ? 3.0 : -1.0, i == 2 ? -3.0 : 1.0, 0.0, 1.0); }
        float4 At(int2 q) { return pic.Load(int3(clamp(q, int2(0, 0), size - 1), 0)); }
        float4 PS(float4 p : SV_Position) : SV_Target
        {
            float2 q = (p.xy - float2(origin)) * ratio - 0.5;
            int2 i = int2(floor(q)); float2 f = q - float2(i);
            return lerp(lerp(At(i), At(i + int2(1, 0)), f.x), lerp(At(i + int2(0, 1)), At(i + int2(1, 1)), f.x), f.y);
        }
        """;

    private static nint Compile(string entry, string target)
    {
        var src = Encoding.ASCII.GetBytes(Shader); nint code = 0, err = 0; int hr;
        fixed (byte* p = src) hr = D3DCompile(p, (nuint)src.Length, null, 0, 0, entry, target, 0, 0, &code, &err);
        string why = err != 0 ? Marshal.PtrToStringAnsi((nint)BlobData(err)) ?? "" : ""; PresentHook.Release(err);
        if (hr < 0) throw new Exception($"shader {entry} failed (0x{hr:X8}) {why}");
        return code;
    }
    private static void* BlobData(nint b) => ((delegate* unmanaged[Stdcall]<nint, void*>)V(b, 3))(b);
    private static nuint BlobSize(nint b) => ((delegate* unmanaged[Stdcall]<nint, nuint>)V(b, 4))(b);

    private void MakePipeline()
    {
        // Root signature: [0] a table with our picture (t0), [1] two numbers with its position (b0)
        var range = stackalloc uint[] { 0, 1, 0, 0, 0xFFFFFFFF };
        byte* pars = stackalloc byte[64]; new Span<byte>(pars, 64).Clear();
        *(uint*)pars = 0; *(uint*)(pars + 8) = 1; *(nint*)(pars + 16) = (nint)range; *(uint*)(pars + 24) = 5;       // pixel shader only
        *(uint*)(pars + 32) = 1; *(uint*)(pars + 48) = 6; *(uint*)(pars + 56) = 5;
        byte* rs = stackalloc byte[40]; new Span<byte>(rs, 40).Clear(); *(uint*)rs = 2; *(nint*)(rs + 8) = (nint)pars;
        nint blob = 0, err = 0; Ok(D3D12SerializeRootSignature(rs, 1, &blob, &err), "SerializeRootSignature"); PresentHook.Release(err);
        Guid id = IidRoot; nint o = 0;
        Ok(((delegate* unmanaged[Stdcall]<nint, uint, void*, nuint, Guid*, nint*, int>)V(_device, 16))(_device, 0, BlobData(blob), BlobSize(blob), &id, &o), "CreateRootSignature"); _root = o; PresentHook.Release(blob);

        nint vs = Compile("VS", "vs_5_0"), ps = Compile("PS", "ps_5_0");
        byte* d = stackalloc byte[656]; new Span<byte>(d, 656).Clear();                // D3D12_GRAPHICS_PIPELINE_STATE_DESC by offset
        void U(int at, uint v) => *(uint*)(d + at) = v;
        *(nint*)d = _root; *(void**)(d + 8) = BlobData(vs); *(nuint*)(d + 16) = BlobSize(vs); *(void**)(d + 24) = BlobData(ps); *(nuint*)(d + 32) = BlobSize(ps);
        for (int i = 0; i < 8; i++)
        {   // premultiplied: ours + game * (1 - our alpha); the frame's own alpha is left alone
            int b = 128 + i * 40; U(b, i == 0 ? 1u : 0); U(b + 8, 2); U(b + 12, i == 0 ? 6u : 1); U(b + 16, 1); U(b + 20, i == 0 ? 1u : 2); U(b + 24, i == 0 ? 2u : 1); U(b + 28, 1); U(b + 32, 4); d[b + 36] = (byte)(i == 0 ? 7 : 15);
        }
        U(448, 0xFFFFFFFF); U(452, 3); U(456, 1); U(476, 1);                         // all samples; solid, no culling, depth clip
        U(504, 8); foreach (int f in new[] { 516, 532 }) { U(f, 1); U(f + 4, 1); U(f + 8, 1); U(f + 12, 8); }
        U(572, 3); U(576, 1); U(580, _format); U(616, 1);                            // triangles, one target, no multisampling
        id = IidPso;
        Ok(((delegate* unmanaged[Stdcall]<nint, void*, Guid*, nint*, int>)V(_device, 10))(_device, d, &id, &o), "CreateGraphicsPipelineState"); _pso = o;
        PresentHook.Release(vs); PresentHook.Release(ps);
    }

    [StructLayout(LayoutKind.Sequential)] private struct BarrierDesc { public uint Type, Flags; public nint Resource; public uint Sub, Before, After; }
    [StructLayout(LayoutKind.Sequential)] private struct CopyPlace { public nint Resource; public uint Type, Pad; public ulong Offset; public uint Format, W, H, D, RowPitch, Pad2; }
    [StructLayout(LayoutKind.Sequential)] private struct ResDesc { public uint Dimension; public ulong Alignment, Width; public uint Height; public ushort Depth, Mips; public uint Format, Samples, Quality, Layout, Flags; }
    private static readonly Guid IidAllocator = new("6102dee4-af59-4b09-b999-b44d73f09b24"), IidList = new("5b160d0f-ac1b-4185-8ba8-b3ae42a5a455"), IidRoot = new("c54a6b66-72df-4ee8-8be5-a946a1429214"),
        IidPso = new("765a30f3-f624-4c6f-a828-ace948622445"), IidHeap = new("8efb471d-616c-4f49-90f7-127bb763fa51"), IidResource = new("696442be-a72e-4059-bc79-5b5c98040fad"), IidFence = new("0a753dcf-c4d8-4b91-adf6-be5a60d95a76");
    [DllImport("d3dcompiler_47", CharSet = CharSet.Ansi)] private static extern int D3DCompile(byte* src, nuint n, string? name, nint defines, nint include, string entry, string target, uint f1, uint f2, nint* code, nint* err);
    [DllImport("d3d12")] private static extern int D3D12SerializeRootSignature(void* desc, uint version, nint* blob, nint* err);
    [DllImport("kernel32")] private static extern nint CreateEventW(nint sa, int manual, int initial, nint name);
    [DllImport("kernel32")] private static extern uint WaitForSingleObject(nint h, uint ms);
}
