using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace TeamToPhone
{
    /// <summary>Deserializer for Blink SerializedScriptValue (v21) + V8 ValueSerializer (v15) payloads.</summary>
    class V8Deser
    {
        byte[] d;
        int pos;
        int end;
        List<object> ids = new List<object>();

        V8Deser(byte[] data, int start)
        {
            d = data;
            pos = start;
            end = data.Length;
        }

        /// <summary>Checks whether the record value starts (after a 1-3 byte varint prefix) with an SSV header.</summary>
        public static int SsvOffset(byte[] v)
        {
            if (v == null) return -1;
            for (int off = 1; off <= 3; off++)
            {
                if (v.Length > off + 2 && v[off] == 0xFF && v[off + 1] == 0x15) return off;
            }
            return -1;
        }

        public static object Decode(byte[] v)
        {
            int off = SsvOffset(v);
            if (off < 0) return null;
            V8Deser r = new V8Deser(v, off);
            int t = r.ReadTag();
            if (t != 0xFF) return null;
            r.Varint(); // Blink SSV version (21)
            if (r.PeekTag() == 0xFE)
            {
                r.ReadTag();
                r.pos += 12; // trailer offset (8) + size (4)
            }
            int t2 = r.ReadTag();
            if (t2 != 0xFF) return null;
            r.Varint(); // V8 serializer version (15)
            return r.ReadObject();
        }

        int Byte()
        {
            if (pos >= end) throw new EndOfStreamException();
            return d[pos++];
        }

        ulong Varint()
        {
            ulong result = 0;
            int shift = 0;
            while (true)
            {
                int b = Byte();
                result |= (ulong)(b & 0x7F) << shift;
                if ((b & 0x80) == 0) return result;
                shift += 7;
                if (shift > 63) return result;
            }
        }

        long Zigzag()
        {
            ulong v = Varint();
            return (long)(v >> 1) ^ -(long)(v & 1);
        }

        int ReadTag()
        {
            while (true)
            {
                int t = Byte();
                if (t != 0) return t;
            }
        }

        int PeekTag()
        {
            int p = pos;
            while (p < end)
            {
                int t = d[p];
                if (t != 0) return t;
                p++;
            }
            return -1;
        }

        int NewId()
        {
            ids.Add(null);
            return ids.Count - 1;
        }

        string ReadStringBody(int tag)
        {
            if (tag == 'S')
            {
                int n = (int)Varint();
                string s = Encoding.UTF8.GetString(d, pos, n);
                pos += n;
                return s;
            }
            if (tag == '"')
            {
                int n = (int)Varint();
                string s = Encoding.GetEncoding(28591).GetString(d, pos, n);
                pos += n;
                return s;
            }
            if (tag == 'c')
            {
                int n = (int)Varint();
                string s = Encoding.Unicode.GetString(d, pos, n);
                pos += n;
                return s;
            }
            throw new InvalidDataException("bad string tag " + tag);
        }

        string ReadString()
        {
            return ReadStringBody(ReadTag());
        }

        object ReadObject()
        {
            int tag = ReadTag();
            return ReadValue(tag);
        }

        static string KeyToString(object k)
        {
            if (k is string) return (string)k;
            if (k == null) return "null";
            if (k is bool) return ((bool)k) ? "true" : "false";
            if (k is double) return ((double)k).ToString("R", System.Globalization.CultureInfo.InvariantCulture);
            return Convert.ToString(k, System.Globalization.CultureInfo.InvariantCulture);
        }

        object ReadValue(int tag)
        {
            switch (tag)
            {
                case '_': // undefined
                case '0': // null
                    return null;
                case 'T': return true;
                case 'F': return false;
                case '-': return null; // hole
                case 'I': return Zigzag();
                case 'U': return (long)Varint();
                case 'N':
                    {
                        double dv = BitConverter.ToDouble(d, pos);
                        pos += 8;
                        return dv;
                    }
                case 'Z':
                    {
                        ulong bitfield = Varint();
                        int nbytes = (int)(((bitfield >> 1) + 7) / 8);
                        pos += nbytes;
                        return 0L;
                    }
                case 'S':
                case '"':
                case 'c':
                    return ReadStringBody(tag);
                case '^':
                    {
                        int idx = (int)Varint();
                        if (idx >= 0 && idx < ids.Count) return ids[idx];
                        throw new InvalidDataException("bad object ref");
                    }
                case 'o': // JSObject
                    {
                        int id = NewId();
                        Dictionary<string, object> obj = new Dictionary<string, object>();
                        ids[id] = obj;
                        while (true)
                        {
                            int t = PeekTag();
                            if (t == '{')
                            {
                                ReadTag();
                                break;
                            }
                            if (t < 0) throw new EndOfStreamException();
                            object k = ReadObject();
                            object v = ReadObject();
                            obj[KeyToString(k)] = v;
                        }
                        Varint(); // num properties
                        return obj;
                    }
                case 'a': // sparse array
                    {
                        Varint(); // length
                        int id = NewId();
                        Dictionary<string, object> obj = new Dictionary<string, object>();
                        ids[id] = obj;
                        while (true)
                        {
                            int t = PeekTag();
                            if (t == '@')
                            {
                                ReadTag();
                                break;
                            }
                            if (t < 0) throw new EndOfStreamException();
                            object k = ReadObject();
                            object v = ReadObject();
                            obj[KeyToString(k)] = v;
                        }
                        Varint(); // num props
                        Varint(); // length
                        return obj;
                    }
                case 'A': // dense array
                    {
                        int length = (int)Varint();
                        int id = NewId();
                        List<object> arr = new List<object>(length);
                        ids[id] = arr;
                        for (int i = 0; i < length; i++)
                        {
                            if (PeekTag() == '-')
                            {
                                ReadTag();
                                arr.Add(null);
                                continue;
                            }
                            arr.Add(ReadObject());
                        }
                        while (true)
                        {
                            int t = PeekTag();
                            if (t == '$')
                            {
                                ReadTag();
                                break;
                            }
                            if (t < 0) throw new EndOfStreamException();
                            ReadObject();
                            ReadObject();
                        }
                        Varint();
                        Varint();
                        return arr;
                    }
                case 'D': // Date
                    {
                        double dv = BitConverter.ToDouble(d, pos);
                        pos += 8;
                        ids.Add(dv);
                        return dv;
                    }
                case 'y': ids.Add(true); return true;
                case 'x': ids.Add(false); return false;
                case 'n':
                    {
                        double dv = BitConverter.ToDouble(d, pos);
                        pos += 8;
                        ids.Add(dv);
                        return dv;
                    }
                case 'z':
                    {
                        ulong bitfield = Varint();
                        int nbytes = (int)(((bitfield >> 1) + 7) / 8);
                        pos += nbytes;
                        ids.Add(0L);
                        return 0L;
                    }
                case 's':
                    {
                        string s = ReadString();
                        ids.Add(s);
                        return s;
                    }
                case 'R':
                    {
                        string pattern = ReadString();
                        Varint();
                        string val = "/" + pattern + "/";
                        ids.Add(val);
                        return val;
                    }
                case ';': // Map
                    {
                        int id = NewId();
                        Dictionary<string, object> obj = new Dictionary<string, object>();
                        ids[id] = obj;
                        while (true)
                        {
                            int t = PeekTag();
                            if (t == ':')
                            {
                                ReadTag();
                                break;
                            }
                            if (t < 0) throw new EndOfStreamException();
                            object k = ReadObject();
                            object v = ReadObject();
                            obj[KeyToString(k)] = v;
                        }
                        Varint();
                        return obj;
                    }
                case '\'': // Set
                    {
                        int id = NewId();
                        List<object> obj = new List<object>();
                        ids[id] = obj;
                        while (true)
                        {
                            int t = PeekTag();
                            if (t == ',')
                            {
                                ReadTag();
                                break;
                            }
                            if (t < 0) throw new EndOfStreamException();
                            obj.Add(ReadObject());
                        }
                        Varint();
                        return obj;
                    }
                case 'B': // ArrayBuffer
                case 'C': // immutable ArrayBuffer
                    {
                        int n = (int)Varint();
                        byte[] data = new byte[n];
                        Buffer.BlockCopy(d, pos, data, 0, n);
                        pos += n;
                        ids.Add(data);
                        return data;
                    }
                case '~': // resizable ArrayBuffer
                    {
                        int n = (int)Varint();
                        Varint();
                        byte[] data = new byte[n];
                        Buffer.BlockCopy(d, pos, data, 0, n);
                        pos += n;
                        ids.Add(data);
                        return data;
                    }
                case 'V': // ArrayBufferView
                    {
                        int subtag = (int)Varint();
                        int byteOffset = (int)Varint();
                        int byteLength = (int)Varint();
                        Varint(); // flags
                        int id = NewId();
                        object buf = ids.Count >= 2 ? ids[ids.Count - 2] : null;
                        byte[] data = null;
                        byte[] bb = buf as byte[];
                        if (bb != null && byteOffset >= 0 && byteOffset + byteLength <= bb.Length)
                        {
                            data = new byte[byteLength];
                            Buffer.BlockCopy(bb, byteOffset, data, 0, byteLength);
                        }
                        ids[id] = data;
                        return data;
                    }
                case '?': // verify object count
                    Varint();
                    return ReadObject();
                default:
                    throw new InvalidDataException("unknown tag 0x" + tag.ToString("x2") + (tag >= 32 && tag < 127 ? " '" + (char)tag + "'" : ""));
            }
        }
    }
}
