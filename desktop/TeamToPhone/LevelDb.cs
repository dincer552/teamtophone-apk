using System;
using System.Collections.Generic;
using System.IO;

namespace TeamToPhone
{
    /// <summary>Minimal LevelDB table (.ldb/.sst) + write-ahead log (.log) reader.</summary>
    static class LevelDb
    {
        public const ulong Magic = 0xDB4775248B80FB57UL;

        public static ulong Varint(byte[] buf, ref int pos)
        {
            ulong result = 0;
            int shift = 0;
            while (true)
            {
                byte b = buf[pos++];
                result |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) return result;
                shift += 7;
                if (shift > 63) return result;
            }
        }

        public static byte[] SnappyDecompress(byte[] data, int start, int length)
        {
            int pos = start;
            int end = start + length;
            // uncompressed length varint
            ulong ulen = 0;
            int shift = 0;
            while (pos < end)
            {
                byte b = data[pos++];
                ulen |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) break;
                shift += 7;
            }
            byte[] output = new byte[ulen];
            int outPos = 0;
            while (pos < end)
            {
                byte tag = data[pos++];
                int t = tag & 3;
                if (t == 0)
                {
                    int len = tag >> 2;
                    if (len < 60)
                    {
                        len += 1;
                    }
                    else
                    {
                        int nb = len - 59;
                        len = 0;
                        for (int i = 0; i < nb; i++) len |= data[pos + i] << (8 * i);
                        pos += nb;
                        len += 1;
                    }
                    Buffer.BlockCopy(data, pos, output, outPos, len);
                    pos += len;
                    outPos += len;
                }
                else
                {
                    int len;
                    int offset;
                    if (t == 1)
                    {
                        len = ((tag >> 2) & 7) + 4;
                        offset = ((tag >> 5) << 8) | data[pos];
                        pos += 1;
                    }
                    else if (t == 2)
                    {
                        len = (tag >> 2) + 1;
                        offset = data[pos] | (data[pos + 1] << 8);
                        pos += 2;
                    }
                    else
                    {
                        len = (tag >> 2) + 1;
                        offset = data[pos] | (data[pos + 1] << 8) | (data[pos + 2] << 16) | (data[pos + 3] << 24);
                        pos += 4;
                    }
                    if (offset <= 0 || offset > outPos) throw new InvalidDataException("bad snappy offset");
                    int src = outPos - offset;
                    for (int i = 0; i < len; i++)
                    {
                        output[outPos + i] = output[src + i];
                    }
                    outPos += len;
                }
            }
            if (outPos != output.Length)
            {
                byte[] trimmed = new byte[outPos];
                Buffer.BlockCopy(output, 0, trimmed, 0, outPos);
                return trimmed;
            }
            return output;
        }

        static void ParseBlockEntries(byte[] block, int blockLen, List<KeyValuePair<byte[], byte[]>> output)
        {
            if (blockLen < 4) return;
            int numRestarts = BitConverter.ToInt32(block, blockLen - 4);
            int end = blockLen - 4 - 4 * numRestarts;
            int pos = 0;
            byte[] prevKey = new byte[0];
            while (pos < end)
            {
                ulong shared = Varint(block, ref pos);
                ulong nonShared = Varint(block, ref pos);
                ulong vlen = Varint(block, ref pos);
                byte[] key = new byte[shared + nonShared];
                Buffer.BlockCopy(prevKey, 0, key, 0, (int)shared);
                Buffer.BlockCopy(block, pos, key, (int)shared, (int)nonShared);
                pos += (int)nonShared;
                byte[] val = new byte[vlen];
                Buffer.BlockCopy(block, pos, val, 0, (int)vlen);
                pos += (int)vlen;
                prevKey = key;
                output.Add(new KeyValuePair<byte[], byte[]>(key, val));
            }
        }

        static byte[] ReadBlock(FileStream f, long offset, int size)
        {
            byte[] raw = new byte[size];
            f.Seek(offset, SeekOrigin.Begin);
            int read = 0;
            while (read < size)
            {
                int n = f.Read(raw, read, size - read);
                if (n <= 0) break;
                read += n;
            }
            f.Seek(offset + size, SeekOrigin.Begin);
            int ctype = f.ReadByte();
            if (ctype == 0) return raw;
            if (ctype == 1)
            {
                byte[] dec = SnappyDecompress(raw, 0, size);
                return dec;
            }
            throw new InvalidDataException("unsupported block compression " + ctype);
        }

        public static void ReadTable(string path, List<KeyValuePair<byte[], byte[]>> output)
        {
            using (FileStream f = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            {
                long fsize = f.Length;
                if (fsize < 48) return;
                byte[] footer = new byte[48];
                f.Seek(fsize - 48, SeekOrigin.Begin);
                f.Read(footer, 0, 48);
                ulong magic = BitConverter.ToUInt64(footer, 40);
                if (magic != Magic) throw new InvalidDataException("bad magic in " + path);
                int p = 0;
                Varint(footer, ref p); // metaindex offset
                Varint(footer, ref p); // metaindex size
                ulong ioff = Varint(footer, ref p);
                ulong isize = Varint(footer, ref p);
                byte[] indexBlock = ReadBlock(f, (long)ioff, (int)isize);
                List<KeyValuePair<byte[], byte[]>> indexEntries = new List<KeyValuePair<byte[], byte[]>>();
                ParseBlockEntries(indexBlock, indexBlock.Length, indexEntries);
                foreach (KeyValuePair<byte[], byte[]> idx in indexEntries)
                {
                    byte[] handle = idx.Value;
                    if (handle == null || handle.Length == 0) continue;
                    int hp = 0;
                    ulong off = Varint(handle, ref hp);
                    ulong sz = Varint(handle, ref hp);
                    byte[] block = ReadBlock(f, (long)off, (int)sz);
                    ParseBlockEntries(block, block.Length, output);
                }
            }
        }

        public static void ReadLog(string path, List<KeyValuePair<byte[], byte[]>> output)
        {
            byte[] data = File.ReadAllBytes(path);
            int n = data.Length;
            int pos = 0;
            byte[] pending = null;
            while (pos + 7 <= n)
            {
                int blockLeft = 32768 - (pos % 32768);
                if (blockLeft < 7)
                {
                    pos += blockLeft;
                    continue;
                }
                int length = data[pos + 4] | (data[pos + 5] << 8);
                int rtype = data[pos + 6];
                pos += 7;
                if (rtype == 0 && length == 0) continue;
                if (pos + length > n) break;
                byte[] chunk = new byte[length];
                Buffer.BlockCopy(data, pos, chunk, 0, length);
                pos += length;
                byte[] batch;
                if (rtype == 1) batch = chunk;
                else if (rtype == 2) { pending = chunk; continue; }
                else if (rtype == 3) { pending = Concat(pending, chunk); continue; }
                else if (rtype == 4) { batch = Concat(pending, chunk); pending = null; }
                else continue;
                if (batch.Length < 12) continue;
                int p = 12;
                while (p < batch.Length)
                {
                    byte tag = batch[p++];
                    ulong klen = Varint(batch, ref p);
                    byte[] key = new byte[klen];
                    Buffer.BlockCopy(batch, p, key, 0, (int)klen);
                    p += (int)klen;
                    if (tag == 1)
                    {
                        ulong vlen = Varint(batch, ref p);
                        byte[] val = new byte[vlen];
                        Buffer.BlockCopy(batch, p, val, 0, (int)vlen);
                        p += (int)vlen;
                        output.Add(new KeyValuePair<byte[], byte[]>(key, val));
                    }
                    else
                    {
                        output.Add(new KeyValuePair<byte[], byte[]>(key, null));
                    }
                }
            }
        }

        static byte[] Concat(byte[] a, byte[] b)
        {
            if (a == null) return b;
            byte[] r = new byte[a.Length + b.Length];
            Buffer.BlockCopy(a, 0, r, 0, a.Length);
            Buffer.BlockCopy(b, 0, r, a.Length, b.Length);
            return r;
        }
    }
}
