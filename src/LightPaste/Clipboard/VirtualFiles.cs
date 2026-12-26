using System;
using System.IO;
using System.Text;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.ComTypes;
using ComData = System.Runtime.InteropServices.ComTypes.IDataObject;
using ComEnum = System.Runtime.InteropServices.ComTypes.IEnumFORMATETC;

namespace LightPaste
{
    // Windows Shell virtual files. Provide each indexed stream only on demand.
    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class VirtualFiles : ComData
    {
        [DllImport("shlwapi.dll", ExactSpelling = true)]
        static extern IntPtr SHCreateMemStream(byte[] data, uint length);
        internal readonly Parcel Item;
        internal static readonly short Descriptors = (short)ClipboardBridge.RegisterClipboardFormat("FileGroupDescriptorW");
        internal static readonly short Contents = (short)ClipboardBridge.RegisterClipboardFormat("FileContents");
        static readonly short Effect = (short)ClipboardBridge.RegisterClipboardFormat("Preferred DropEffect");
        static readonly short Exclude = (short)ClipboardBridge.RegisterClipboardFormat("ExcludeClipboardContentFromMonitorProcessing");
        const int Unsupported = unchecked((int)0x80040064), NoAdvise = unchecked((int)0x80040003);
        internal VirtualFiles(Parcel item)
        {
            Item = item;
        }

        byte[] Describe()
        {
            // FILEGROUPDESCRIPTORW: count, then 592-byte FILEDESCRIPTORW entries.
            byte[] data = new byte[4 + Item.Parts.Length * 592];
            using (var w = new BinaryWriter(new MemoryStream(data)))
            {
                w.Write(Item.Parts.Length);
                for (int i = 0; i < Item.Parts.Length; i++)
                {
                    int pos = 4 + 592 * i;
                    var part = Item.Parts[i];
                    w.BaseStream.Position = pos;
                    w.Write(0x8044u);
                    w.BaseStream.Position = pos + 36;
                    w.Write(0x80u);
                    w.BaseStream.Position = pos + 68;
                    w.Write(part.Data.Length);
                    w.Write(Encoding.Unicode.GetBytes(part.Name));
                }
            }

            return data;
        }

        internal static FORMATETC Format(short id, int index = -1)
        {
            return new FORMATETC
            {
                cfFormat = id,
                dwAspect = DVASPECT.DVASPECT_CONTENT,
                lindex = index,
                tymed = id == Contents ? TYMED.TYMED_ISTREAM : TYMED.TYMED_HGLOBAL
            };
        }

        public int QueryGetData(ref FORMATETC f)
        {
            if (f.dwAspect != DVASPECT.DVASPECT_CONTENT)
                return Unsupported;
            short id = f.cfFormat;
            if (id == Contents && (f.tymed & (TYMED.TYMED_ISTREAM | TYMED.TYMED_HGLOBAL)) != 0 && f.lindex >= -1 && f.lindex < Item.Parts.Length)
                return 0;
            if ((id == Descriptors || id == Effect || id == Exclude) && (f.tymed & TYMED.TYMED_HGLOBAL) != 0)
                return 0;
            return Unsupported;
        }

        public void GetData(ref FORMATETC f, out STGMEDIUM m)
        {
            if (QueryGetData(ref f) != 0)
                throw new COMException("Format", Unsupported);
            m = new STGMEDIUM();
            if (f.cfFormat == Contents)
            {
                var bytes = Item.Parts[Math.Max(0, f.lindex)].Data;
                if ((f.tymed & TYMED.TYMED_ISTREAM) != 0)
                {
                    m.tymed = TYMED.TYMED_ISTREAM;
                    m.unionmember = SHCreateMemStream(bytes, (uint)bytes.Length);
                    if (m.unionmember == IntPtr.Zero)
                        throw new OutOfMemoryException();
                }
                else
                {
                    m.tymed = TYMED.TYMED_HGLOBAL;
                    m.unionmember = ClipboardBridge.Block(bytes);
                }
            }
            else
            {
                m.tymed = TYMED.TYMED_HGLOBAL;
                m.unionmember = ClipboardBridge.Block(f.cfFormat == Descriptors ? Describe() : BitConverter.GetBytes(f.cfFormat == Effect ? 1 : 0));
            }
        }

        public ComEnum EnumFormatEtc(DATADIR direction)
        {
            if (direction != DATADIR.DATADIR_GET)
                throw new NotImplementedException();
            return new Formats(new[] { Format(Descriptors), Format(Contents, 0), Format(Effect), Format(Exclude) });
        }

        public void GetDataHere(ref FORMATETC f, ref STGMEDIUM m)
        {
            throw new NotImplementedException();
        }

        public int GetCanonicalFormatEtc(ref FORMATETC f, out FORMATETC output)
        {
            output = f;
            output.ptd = IntPtr.Zero;
            return 0x40130;
        }

        public void SetData(ref FORMATETC f, ref STGMEDIUM m, bool release)
        {
            throw new NotImplementedException();
        }

        public int DAdvise(ref FORMATETC f, ADVF flags, IAdviseSink s, out int n)
        {
            n = 0;
            return NoAdvise;
        }

        public void DUnadvise(int n)
        {
            throw new COMException("Advise", NoAdvise);
        }

        public int EnumDAdvise(out IEnumSTATDATA e)
        {
            e = null;
            return NoAdvise;
        }
    }

    [ComVisible(true), ClassInterface(ClassInterfaceType.None)]
    public sealed class Formats : ComEnum
    {
        readonly FORMATETC[] list;
        int pos;
        public Formats(FORMATETC[] items, int index = 0)
        {
            list = items;
            pos = index;
        }

        public int Next(int n, FORMATETC[] result, int[] fetched)
        {
            int count = 0;
            while (count < n && pos < list.Length)
                result[count++] = list[pos++];
            if (fetched != null && fetched.Length > 0)
                fetched[0] = count;
            return count == n ? 0 : 1;
        }

        public int Skip(int n)
        {
            int end = pos + n;
            pos = Math.Min(list.Length, end);
            return end == pos ? 0 : 1;
        }

        public int Reset()
        {
            pos = 0;
            return 0;
        }

        public void Clone(out ComEnum other)
        {
            other = new Formats(list, pos);
        }
    }
}
