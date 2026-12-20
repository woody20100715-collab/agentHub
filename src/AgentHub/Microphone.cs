using System;
using System.Collections.Generic;
using System.IO;
using System.Runtime.InteropServices;
using System.Threading;

namespace AgentHub
{
    // One owner thread handles all WinMM calls, including reset and release.
    // Windows signals an event when a buffer is ready. No work runs in a driver callback.
    internal static class Microphone
    {
        [StructLayout(LayoutKind.Sequential,Pack=2)]
        struct Format {
            public ushort Tag,Channels;
            public uint Rate,ByteRate;
            public ushort BlockAlign,Bits,Extra;
        }
        [StructLayout(LayoutKind.Sequential)]
        struct Header {
            public IntPtr Data;
            public uint Capacity,Recorded;
            public UIntPtr User;
            public uint Flags,Loops;
            public IntPtr Next;
            public UIntPtr Reserved;
        }
        const uint Mapper=0xffffffff, EventCallback=0x50000, Done=1;
        const int FrameBytes=1024;
        static readonly uint HeaderSize=(uint)Marshal.SizeOf(typeof(Header));

        [DllImport("winmm.dll")] static extern uint waveInOpen(out IntPtr h,uint index,ref Format format,IntPtr signal,IntPtr instance,uint flags);
        [DllImport("winmm.dll")] static extern uint waveInPrepareHeader(IntPtr h,IntPtr header,uint size);
        [DllImport("winmm.dll")] static extern uint waveInAddBuffer(IntPtr h,IntPtr header,uint size);
        [DllImport("winmm.dll")] static extern uint waveInStart(IntPtr h);
        [DllImport("winmm.dll")] static extern uint waveInReset(IntPtr h);
        [DllImport("winmm.dll")] static extern uint waveInUnprepareHeader(IntPtr h,IntPtr header,uint size);
        [DllImport("winmm.dll")] static extern uint waveInClose(IntPtr h);

        static void Check(uint error)
        {
            if (error==0) return;
            if (error==4) throw new IOException("麦克风被占用，请关闭独占录音的程序后重试。");
            if (error==5) throw new IOException("未找到麦克风，请检查 Windows 默认输入设备。");
            if (error==32) throw new IOException("麦克风不支持当前录音格式，请更换默认输入设备。");
            throw new IOException("无法录音，请检查系统的麦克风权限和输入设备（"+error+"）。");
        }
        static Header ReadHeader(IntPtr address)
        {
            return (Header)Marshal.PtrToStructure(address,typeof(Header));
        }
        static void Deliver(Header header,Action<byte[]> write)
        {
            if (header.Recorded>FrameBytes || (header.Recorded&1)!=0) throw new IOException("麦克风返回的数据格式异常。");
            if (header.Recorded==0) return;
            var frame=new byte[header.Recorded];
            Marshal.Copy(header.Data,frame,0,frame.Length);
            write(frame);
        }
        internal static void Capture(WaitHandle stop,Action<byte[]> write)
        {
            if (stop.WaitOne(0)) return;
            var format=new Format { Tag=1,Channels=1,Rate=16000,ByteRate=32000,BlockAlign=2,Bits=16 };
            using (var signal=new AutoResetEvent(false)) {
                var events=new WaitHandle[]{stop,signal};
                var buffers=new List<IntPtr>();
                IntPtr handle;
                Check(waveInOpen(out handle,Mapper,ref format,signal.SafeWaitHandle.DangerousGetHandle(),IntPtr.Zero,EventCallback));
                bool reset=false;
                try {
                    for (int i=0;i<10;i++) {
                        // Header and PCM data share one allocation, held until unprepare.
                        var address=Marshal.AllocHGlobal((int)HeaderSize+FrameBytes);
                        var header=new Header {Data=IntPtr.Add(address,(int)HeaderSize),Capacity=FrameBytes};
                        Marshal.StructureToPtr(header,address,false);
                        uint status=waveInPrepareHeader(handle,address,HeaderSize);
                        if (status!=0) { Marshal.FreeHGlobal(address);Check(status); }
                        buffers.Add(address);
                        Check(waveInAddBuffer(handle,address,HeaderSize));
                    }
                    if (stop.WaitOne(0)) return;
                    Check(waveInStart(handle));
                    int next=0;
                    for (;;) {
                        int signaled=WaitHandle.WaitAny(events,4000);
                        if (signaled==0) break;
                        if (signaled==WaitHandle.WaitTimeout) throw new IOException("麦克风没有返回音频，请检查设备连接和权限。");
                        while (!stop.WaitOne(0)) {
                            var ptr=buffers[next];
                            var header=ReadHeader(ptr);
                            if ((header.Flags&Done)==0) break;
                            Deliver(header,write);
                            Check(waveInAddBuffer(handle,ptr,HeaderSize));
                            next=(next+1)%buffers.Count;
                        }
                    }
                    Check(waveInReset(handle));
                    reset=true;
                    for (int i=0;i<buffers.Count;i++) {
                        var header=ReadHeader(buffers[(next+i)%buffers.Count]);
                        if ((header.Flags&Done)!=0) Deliver(header,write);
                    }
                } finally {
                    if (!reset) waveInReset(handle);
                    foreach (var ptr in buffers) {
                        uint status=waveInUnprepareHeader(handle,ptr,HeaderSize);
                        if (status==0) Marshal.FreeHGlobal(ptr);
                    }
                    waveInClose(handle);
                }
            }
        }
    }
}
