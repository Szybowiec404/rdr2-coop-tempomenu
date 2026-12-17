// Story Mode only: temporarily normalize the two ability data scales in a verified 1491.50 layout.
// The game still owns activation, effects, rank, marking, and the meter. Discovery is read-only and
// refuses ambiguous layouts. Only the script thread writes, and only while a game peer is present.
using System;
using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Threading;

namespace RDR2Coop.Mod
{
    static class AbilityTempo
    {
        const uint MemCommit = 0x1000, MemPrivate = 0x20000, PageReadWrite = 0x04;
        const int Block = 256 * 1024, ScanBudget = 768 * 1024 * 1024, LargestRegion = 64 * 1024 * 1024;

        // The name, trigger, activation and failed-activation hashes precede the scalars. All of
        // the adjacent scalars must also match; only the first scalar can be changed or restored.
        static readonly Layout DeadEye = new Layout("sat_deadeye", "deadeye", Hash("deadeyeempty"),
            new[] { .05f, 1f, 1f, 4.65f, 0f, 0f, 0f, 0f, 1.25f, 0f, 1f, .5f });
        static readonly Layout EagleEye = new Layout("sat_eagle_eye", "eagleeye", 0x30940FD1,
            new[] { 1f, 1f, 1f, 4.5f, 11.25f, 7.5f, 0f, 2f, 1.25f, 45f, 1f, 1f });

        static volatile Result _discovery;
        static bool _scanning, _reported, _failed;
        static bool _deadChanged, _eagleChanged;

        internal static void Tick()
        {
            if (_failed || (_deadChanged && _eagleChanged)) return;
            if (!_scanning)
            {
                _scanning = true;
                new Thread(Discover) { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Co-op ability tempo lookup" }.Start();
            }
            var result = _discovery;
            if (result == null) return;
            if (!_reported)
            {
                CoopScript.Log("slow motion: " + result.Detail);
                _reported = true;
            }
            if (result.Dead == null || result.Eagle == null) return;

            _deadChanged = result.Dead.Write(result.Dead.NativeScale, 1f);
            _eagleChanged = _deadChanged && result.Eagle.Write(result.Eagle.NativeScale, 1f);
            if (_deadChanged && _eagleChanged)
            {
                CoopScript.Log("slow motion: native eye data set to real-time while a game partner is present");
                return;
            }
            Restore();
            _failed = true;
            CoopScript.Log("slow motion: eye data changed during discovery; real-time eye override stopped");
        }

        internal static void Restore()
        {
            if (!_deadChanged && !_eagleChanged) return;
            var result = _discovery;
            bool dead = !_deadChanged || result.Dead.Write(1f, result.Dead.NativeScale);
            bool eagle = !_eagleChanged || result.Eagle.Write(1f, result.Eagle.NativeScale);
            if (!dead || !eagle)
            {
                _failed = true;
                CoopScript.Log("slow motion: eye data no longer matched the saved layout at restore; restart Story Mode to recover native ability data");
            }
            else CoopScript.Log("slow motion: restored native Dead Eye and Eagle Eye data");
            _deadChanged = _eagleChanged = false;
        }

        static void Discover()
        {
            try
            {
                using (var process = Process.GetCurrentProcess())
                {
                    var version = process.MainModule.FileVersionInfo;
                    if (Environment.OSVersion.Platform != PlatformID.Win32NT || IntPtr.Size != 8 ||
                        version.FileMajorPart != 1 || version.FileMinorPart != 0 || version.FileBuildPart != 1491 || version.FilePrivatePart != 50)
                    {
                        _discovery = new Result("no eye data override on this game build; native eye tempo retained");
                        return;
                    }
                }
                _discovery = FindRecords();
            }
            catch (Exception e)
            {
                _discovery = new Result("could not read native eye data; native eye tempo retained (" + e.GetType().Name + ")");
            }
        }

        static Result FindRecords()
        {
            var buffer = new byte[Block + Layout.Size - 1];
            // The read buffer itself is in the game address space. Skip hits in it so a
            // transient copy created by the scan can't count as an engine data record.
            var pin = GCHandle.Alloc(buffer, GCHandleType.Pinned);
            try { return FindRecords(buffer, pin.AddrOfPinnedObject().ToInt64()); }
            finally { pin.Free(); }
        }

        static Result FindRecords(byte[] buffer, long scratch)
        {
            Site dead = null, eagle = null;
            long cursor = 0, scanned = 0;
            while (cursor < 0x00007FFFFFFFFFFFL && scanned < ScanBudget)
            {
                if (!Query(cursor, out var region)) break;
                long first = region.BaseAddress.ToInt64(), size = (long)region.RegionSize.ToUInt64();
                long end = first + size;
                if (size <= 0 || end <= cursor) break;
                cursor = end;
                if (!Writable(region) || size > LargestRegion) continue;

                for (long offset = 0; offset + Layout.Size <= size && scanned < ScanBudget; offset += Block)
                {
                    int count = (int)Math.Min(buffer.Length, size - offset);
                    long address = first + offset;
                    scanned += count;
                    if (!Read(address, buffer, count)) continue;
                    int starts = Math.Min(Block, count - Layout.Size + 1);
                    for (int i = 0; i < starts; i += sizeof(uint))
                    {
                        if (address + i < scratch + buffer.Length && address + i + Layout.Size > scratch) continue;
                        var hint = buffer[i];
                        if (hint == DeadEye.FirstByte && DeadEye.Match(buffer, i))
                        {
                            if (dead != null) return new Result("ambiguous Dead Eye data; native eye tempo retained");
                            dead = new Site(address + i, DeadEye, BitConverter.ToSingle(buffer, i + Layout.ScaleAt));
                        }
                        if (hint == EagleEye.FirstByte && EagleEye.Match(buffer, i))
                        {
                            if (eagle != null) return new Result("ambiguous Eagle Eye data; native eye tempo retained");
                            eagle = new Site(address + i, EagleEye, BitConverter.ToSingle(buffer, i + Layout.ScaleAt));
                        }
                    }
                }
            }
            if (scanned >= ScanBudget)
                return new Result("ability data scan budget reached before confirming layout uniqueness; native eye tempo retained");
            if (dead == null || eagle == null)
                return new Result($"native eye data layout unconfirmed (Dead Eye: {dead != null}, Eagle Eye: {eagle != null}); native eye tempo retained");
            if (dead.NativeScale >= 1f || eagle.NativeScale >= 1f)
                return new Result("eye scales already contain a real-time value; move the old playerspecialabilities.ymt out before launch");
            return new Result("found a unique pair of native eye data records in the scanned memory", dead, eagle);
        }

        static bool Query(long address, out MemoryRegion region) =>
            VirtualQuery(new IntPtr(address), out region, new UIntPtr((uint)Marshal.SizeOf(typeof(MemoryRegion)))) != UIntPtr.Zero;

        static bool Writable(MemoryRegion region) => region.State == MemCommit && region.Type == MemPrivate && region.Protect == PageReadWrite;

        static bool Read(long address, byte[] buffer, int count) =>
            ReadProcessMemory(new IntPtr(-1), new IntPtr(address), buffer, new UIntPtr((uint)count), out var done) && done.ToUInt64() == (uint)count;

        static uint Hash(string value)
        {
            uint hash = 0;
            foreach (char c in value) { hash += c; hash += hash << 10; hash ^= hash >> 6; }
            hash += hash << 3; hash ^= hash >> 11; return hash + (hash << 15);
        }

        sealed class Result
        {
            internal readonly string Detail;
            internal readonly Site Dead, Eagle;
            internal Result(string detail, Site dead = null, Site eagle = null) { Detail = detail; Dead = dead; Eagle = eagle; }
        }

        sealed class Layout
        {
            internal const int ScaleAt = 16, Size = 68;
            readonly uint _name, _fx, _failedFx;
            readonly float[] _following;
            internal byte FirstByte => (byte)_name;

            internal Layout(string name, string fx, uint failedFx, float[] following)
            { _name = Hash(name); _fx = Hash(fx); _failedFx = failedFx; _following = following; }

            internal bool Match(byte[] bytes, int offset)
            {
                if (BitConverter.ToUInt32(bytes, offset) != _name || BitConverter.ToUInt32(bytes, offset + 4) != 0xFA420B35 ||
                    BitConverter.ToUInt32(bytes, offset + 8) != _fx || BitConverter.ToUInt32(bytes, offset + 12) != _failedFx) return false;
                float scale = BitConverter.ToSingle(bytes, offset + ScaleAt);
                if (!(scale >= .05f && scale <= 1f)) return false;
                for (int i = 0; i < _following.Length; i++)
                    if (BitConverter.ToSingle(bytes, offset + ScaleAt + sizeof(float) * (i + 1)) != _following[i]) return false;
                return true;
            }
        }

        sealed class Site
        {
            readonly long _address;
            readonly Layout _layout;
            internal readonly float NativeScale;
            internal Site(long address, Layout layout, float nativeScale) { _address = address; _layout = layout; NativeScale = nativeScale; }

            internal bool Write(float before, float after)
            {
                if (!Query(_address, out var region) || !Writable(region) ||
                    (ulong)(_address - region.BaseAddress.ToInt64() + Layout.Size) > region.RegionSize.ToUInt64()) return false;
                var record = new byte[Layout.Size];
                if (!Read(_address, record, record.Length) || !_layout.Match(record, 0)) return false;
                float current = BitConverter.ToSingle(record, Layout.ScaleAt);
                if (after < 1f && current == after) return true; // the game already restored the original value
                if (current != before) return false;
                var bytes = BitConverter.GetBytes(after);
                return WriteProcessMemory(new IntPtr(-1), new IntPtr(_address + Layout.ScaleAt), bytes,
                    new UIntPtr(sizeof(float)), out var done) && done.ToUInt64() == sizeof(float);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct MemoryRegion
        {
            internal IntPtr BaseAddress, AllocationBase;
            internal uint AllocationProtect, PartitionAndPadding;
            internal UIntPtr RegionSize;
            internal uint State, Protect, Type;
        }

        [DllImport("kernel32.dll")]
        static extern UIntPtr VirtualQuery(IntPtr address, out MemoryRegion region, UIntPtr length);
        [DllImport("kernel32.dll")]
        static extern bool ReadProcessMemory(IntPtr process, IntPtr address, [Out] byte[] buffer, UIntPtr length, out UIntPtr read);
        [DllImport("kernel32.dll")]
        static extern bool WriteProcessMemory(IntPtr process, IntPtr address, byte[] buffer, UIntPtr length, out UIntPtr written);
    }
}
