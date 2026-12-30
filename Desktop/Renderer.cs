using System;
using System.IO;
using System.Drawing;
using System.Drawing.Imaging;
using System.Reflection;
using System.Runtime.InteropServices;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using static Vortice.Direct3D11.D3D11;
using static Vortice.DXGI.DXGI;

namespace Strategio
{
    internal sealed class Renderer : IDisposable
    {
        readonly ID3D11Device device;
        readonly ID3D11DeviceContext ctx;
        readonly IDXGISwapChain1 swap;
        readonly ID3D11InputLayout layout;
        readonly ID3D11VertexShader vs;
        readonly ID3D11PixelShader ps;
        readonly ID3D11BlendState blend;
        readonly ID3D11RasterizerState raster;
        readonly ID3D11SamplerState sampler;
        readonly ID3D11ShaderResourceView sheet;
        ID3D11Texture2D target;
        ID3D11RenderTargetView view;
        ID3D11Buffer buffer;
        int capacity;
        uint w, h;
        const Format ColorFormat = Format.B8G8R8A8_UNorm;
        public readonly Canvas Canvas = new Canvas(Resource("Type.bytes"));

        static byte[] Resource(string name)
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("Strategio." + name);
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        }

        public unsafe Renderer(IntPtr window)
        {
            var flags = DeviceCreationFlags.BgraSupport;
            var levels = new[] { FeatureLevel.Level_11_0 };
            if (D3D11CreateDevice(null, DriverType.Hardware, flags, levels, out device, out ctx).Failure)
                D3D11CreateDevice(null, DriverType.Warp, flags, levels, out device, out ctx).CheckError();

            if (window != IntPtr.Zero)
            {
                using var factory = CreateDXGIFactory2<IDXGIFactory2>(false);
                swap = factory.CreateSwapChainForHwnd(device, window, new SwapChainDescription1
                {
                    Format = ColorFormat,
                    BufferCount = 2,
                    SampleDescription = new SampleDescription(1, 0),
                    BufferUsage = Usage.RenderTargetOutput,
                    SwapEffect = SwapEffect.FlipDiscard
                });
                factory.MakeWindowAssociation(window, WindowAssociationFlags.IgnoreAltEnter);
            }
            byte[] vertex = Resource("vs.cso");
            vs = device.CreateVertexShader(vertex);
            ps = device.CreatePixelShader(Resource("ps.cso"));
            layout = device.CreateInputLayout(new[]{
                new InputElementDescription("POSITION",0,Format.R32G32_Float,0,0),
                new InputElementDescription("TEXCOORD",0,Format.R32G32_Float,8,0),
                new InputElementDescription("COLOR",0,Format.R32G32B32A32_Float,16,0),
                new InputElementDescription("TEXCOORD",1,Format.R32G32B32A32_Float,32,0)}, vertex);
            blend = device.CreateBlendState(BlendDescription.NonPremultiplied);
            raster = device.CreateRasterizerState(RasterizerDescription.CullNone);
            sampler = device.CreateSamplerState(SamplerDescription.LinearClamp);
            using var atlas = device.CreateTexture2D(new Texture2DDescription(Format.R8_UNorm, Canvas.AtlasSize, Canvas.AtlasSize,
                1, 3, BindFlags.ShaderResource | BindFlags.RenderTarget, ResourceUsage.Default, CpuAccessFlags.None, 1, 0, ResourceOptionFlags.GenerateMips));
            ctx.UpdateSubresource(Canvas.Atlas, atlas, 0, Canvas.AtlasSize);
            sheet = device.CreateShaderResourceView(atlas);
            ctx.GenerateMips(sheet);
        }

        public unsafe void Render(int width, int height)
        {
            if (w != width || h != height)
            {
                w = (uint)width; h = (uint)height;
                ctx.ClearState();
                view?.Dispose(); target?.Dispose();
                if (swap != null)
                {
                    swap.ResizeBuffers(2, w, h, ColorFormat, SwapChainFlags.None).CheckError();
                    target = swap.GetBuffer<ID3D11Texture2D>(0);
                }
                else target = device.CreateTexture2D(new Texture2DDescription(ColorFormat, w, h, 1, 1, BindFlags.RenderTarget));
                view = device.CreateRenderTargetView(target);
            }
            if (capacity < Canvas.Count)
            {
                buffer?.Dispose();
                capacity = Canvas.Vertices.Length;
                buffer = device.CreateBuffer((uint)(capacity * sizeof(Vertex)), BindFlags.VertexBuffer, ResourceUsage.Dynamic, CpuAccessFlags.Write);
            }
            var map = ctx.Map(buffer, MapMode.WriteDiscard, Vortice.Direct3D11.MapFlags.None);
            Canvas.Vertices.AsSpan(0, Canvas.Count).CopyTo(new Span<Vertex>((void*)map.DataPointer, Canvas.Count));
            ctx.Unmap(buffer, 0);
            ctx.OMSetRenderTargets(view);
            ctx.RSSetViewport(0, 0, w, h);
            ctx.OMSetBlendState(blend);
            ctx.RSSetState(raster);
            ctx.IASetPrimitiveTopology(PrimitiveTopology.TriangleList);
            ctx.IASetInputLayout(layout);
            ctx.IASetVertexBuffer(0, buffer, (uint)sizeof(Vertex));
            ctx.VSSetShader(vs);
            ctx.PSSetShader(ps);
            ctx.PSSetShaderResource(0, sheet);
            ctx.PSSetSampler(0, sampler);
            ctx.Draw((uint)Canvas.Count, 0);
            swap?.Present(1, PresentFlags.None).CheckError();
        }

        // Test snapshots use the actual shader and an off-screen target.
        public void Capture(string file)
        {
            using var dest = device.CreateTexture2D(new Texture2DDescription(ColorFormat, w, h, 1, 1, BindFlags.None, ResourceUsage.Staging, CpuAccessFlags.Read));
            ctx.CopyResource(dest, target);
            var map = ctx.Map(dest, 0, MapMode.Read, Vortice.Direct3D11.MapFlags.None);
            using var bmp = new Bitmap((int)w, (int)h, (int)map.RowPitch, PixelFormat.Format32bppRgb, map.DataPointer);
            bmp.Save(file, ImageFormat.Png);
            ctx.Unmap(dest, 0);
        }

        public void Dispose()
        {
            ctx.ClearState();
            buffer?.Dispose(); view?.Dispose(); target?.Dispose(); sheet.Dispose();
            sampler.Dispose(); raster.Dispose(); blend.Dispose(); layout.Dispose();
            vs.Dispose(); ps.Dispose(); swap?.Dispose(); ctx.Dispose(); device.Dispose();
        }
    }
}
