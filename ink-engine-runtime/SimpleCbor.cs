using System;
using System.Text;
using System.Collections.Generic;
using System.IO;

namespace Ink.Runtime
{
    public static class SimpleCbor
    {
        const byte MajorTypeUnsignedInt = 0;
        const byte MajorTypeNegativeInt = 1;
        const byte MajorTypeByteString = 2;
        const byte MajorTypeTextString = 3;
        const byte MajorTypeArray = 4;
        const byte MajorTypeMap = 5;
        const byte MajorTypeSimple = 7;

        const byte AdditionalInfoOneByte = 24;
        const byte AdditionalInfoTwoBytes = 25;
        const byte AdditionalInfoFourBytes = 26;
        const byte AdditionalInfoEightBytes = 27;
        const byte AdditionalInfoIndefinite = 31;

        const byte CborFalse = (MajorTypeSimple << 5) | 20;
        const byte CborTrue = (MajorTypeSimple << 5) | 21;
        const byte CborNull = (MajorTypeSimple << 5) | 22;
        const byte CborFloat32 = (MajorTypeSimple << 5) | AdditionalInfoFourBytes;
        const byte CborFloat64 = (MajorTypeSimple << 5) | AdditionalInfoEightBytes;
        const byte CborBreak = 0xff;

        public static Dictionary<string, object> BytesToDictionary(byte[] data)
        {
            return new Reader(data).ToDictionary();
        }

        public static List<object> BytesToArray(byte[] data)
        {
            return new Reader(data).ToArray();
        }

        class Reader
        {
            byte[] _data;
            int _offset;
            object _rootObject;

            public Reader(byte[] data)
            {
                _data = data;
                _offset = 0;
                _rootObject = ReadDataItem();
            }

            public Dictionary<string, object> ToDictionary()
            {
                return (Dictionary<string, object>)_rootObject;
            }

            public List<object> ToArray()
            {
                return (List<object>)_rootObject;
            }

            byte ReadByte()
            {
                if (_offset >= _data.Length)
                    throw new Exception("Unexpected end of CBOR data at offset " + _offset);
                return _data[_offset++];
            }

            byte[] ReadBytes(int count)
            {
                if (_offset + count > _data.Length)
                    throw new Exception("Unexpected end of CBOR data at offset " + _offset);
                var result = new byte[count];
                Array.Copy(_data, _offset, result, 0, count);
                _offset += count;
                return result;
            }

            ulong ReadArgumentValue(byte additionalInfo)
            {
                if (additionalInfo < 24)
                    return additionalInfo;
                if (additionalInfo == AdditionalInfoOneByte)
                    return ReadByte();
                if (additionalInfo == AdditionalInfoTwoBytes)
                {
                    var bytes = ReadBytes(2);
                    return (ulong)((bytes[0] << 8) | bytes[1]);
                }
                if (additionalInfo == AdditionalInfoFourBytes)
                {
                    var bytes = ReadBytes(4);
                    return (ulong)((bytes[0] << 24) | (bytes[1] << 16) | (bytes[2] << 8) | bytes[3]);
                }
                if (additionalInfo == AdditionalInfoEightBytes)
                {
                    var bytes = ReadBytes(8);
                    ulong val = 0;
                    for (int i = 0; i < 8; i++)
                        val = (val << 8) | bytes[i];
                    return val;
                }
                throw new Exception("Invalid CBOR additional info: " + additionalInfo);
            }

            object ReadDataItem()
            {
                byte initial = ReadByte();
                byte majorType = (byte)(initial >> 5);
                byte additionalInfo = (byte)(initial & 0x1f);

                switch (majorType)
                {
                    case MajorTypeUnsignedInt:
                    {
                        ulong val = ReadArgumentValue(additionalInfo);
                        if (val <= int.MaxValue)
                            return (int)val;
                        return val;
                    }

                    case MajorTypeNegativeInt:
                    {
                        ulong val = ReadArgumentValue(additionalInfo);
                        long negVal = -1 - (long)val;
                        if (negVal >= int.MinValue && negVal <= int.MaxValue)
                            return (int)negVal;
                        return negVal;
                    }

                    case MajorTypeByteString:
                    {
                        if (additionalInfo == AdditionalInfoIndefinite)
                        {
                            var chunks = new List<byte[]>();
                            int totalLen = 0;
                            while (true)
                            {
                                if (_data[_offset] == CborBreak)
                                {
                                    _offset++;
                                    break;
                                }
                                var chunk = (byte[])ReadDataItem();
                                chunks.Add(chunk);
                                totalLen += chunk.Length;
                            }
                            var result = new byte[totalLen];
                            int pos = 0;
                            foreach (var chunk in chunks)
                            {
                                Array.Copy(chunk, 0, result, pos, chunk.Length);
                                pos += chunk.Length;
                            }
                            return result;
                        }
                        ulong len = ReadArgumentValue(additionalInfo);
                        return ReadBytes((int)len);
                    }

                    case MajorTypeTextString:
                    {
                        if (additionalInfo == AdditionalInfoIndefinite)
                        {
                            var sb = new StringBuilder();
                            while (true)
                            {
                                if (_data[_offset] == CborBreak)
                                {
                                    _offset++;
                                    break;
                                }
                                sb.Append((string)ReadDataItem());
                            }
                            return sb.ToString();
                        }
                        ulong len = ReadArgumentValue(additionalInfo);
                        var bytes = ReadBytes((int)len);
                        return Encoding.UTF8.GetString(bytes, 0, bytes.Length);
                    }

                    case MajorTypeArray:
                    {
                        var list = new List<object>();
                        if (additionalInfo == AdditionalInfoIndefinite)
                        {
                            while (true)
                            {
                                if (_data[_offset] == CborBreak)
                                {
                                    _offset++;
                                    break;
                                }
                                list.Add(ReadDataItem());
                            }
                        }
                        else
                        {
                            ulong count = ReadArgumentValue(additionalInfo);
                            for (ulong i = 0; i < count; i++)
                                list.Add(ReadDataItem());
                        }
                        return list;
                    }

                    case MajorTypeMap:
                    {
                        var dict = new Dictionary<string, object>();
                        if (additionalInfo == AdditionalInfoIndefinite)
                        {
                            while (true)
                            {
                                if (_data[_offset] == CborBreak)
                                {
                                    _offset++;
                                    break;
                                }
                                var key = ReadDataItem();
                                var val = ReadDataItem();
                                dict[key.ToString()] = val;
                            }
                        }
                        else
                        {
                            ulong count = ReadArgumentValue(additionalInfo);
                            for (ulong i = 0; i < count; i++)
                            {
                                var key = ReadDataItem();
                                var val = ReadDataItem();
                                dict[key.ToString()] = val;
                            }
                        }
                        return dict;
                    }

                    case MajorTypeSimple:
                    {
                        if (additionalInfo == 20) return false;
                        if (additionalInfo == 21) return true;
                        if (additionalInfo == 22) return null;
                        if (additionalInfo == 23) return null;

                        if (additionalInfo == AdditionalInfoTwoBytes)
                        {
                            var bytes = ReadBytes(2);
                            return HalfToFloat(bytes);
                        }

                        if (additionalInfo == AdditionalInfoFourBytes)
                        {
                            var bytes = ReadBytes(4);
                            if (BitConverter.IsLittleEndian)
                                Array.Reverse(bytes);
                            return BitConverter.ToSingle(bytes, 0);
                        }

                        if (additionalInfo == AdditionalInfoEightBytes)
                        {
                            var bytes = ReadBytes(8);
                            if (BitConverter.IsLittleEndian)
                                Array.Reverse(bytes);
                            return (float)BitConverter.ToDouble(bytes, 0);
                        }

                        if (additionalInfo == AdditionalInfoIndefinite)
                            throw new Exception("Unexpected CBOR break code");

                        return null;
                    }

                    default:
                        throw new Exception("Unknown CBOR major type: " + majorType);
                }
            }

            static float HalfToFloat(byte[] bytes)
            {
                int half = (bytes[0] << 8) | bytes[1];
                int sign = (half >> 15) & 1;
                int exp = (half >> 10) & 0x1f;
                int mant = half & 0x3ff;

                if (exp == 0)
                {
                    return (float)(Math.Pow(-1, sign) * Math.Pow(2, -14) * (mant / 1024.0));
                }
                else if (exp == 31)
                {
                    if (mant == 0)
                        return sign == 0 ? float.PositiveInfinity : float.NegativeInfinity;
                    return float.NaN;
                }
                return (float)(Math.Pow(-1, sign) * Math.Pow(2, exp - 15) * (1 + mant / 1024.0));
            }
        }

        public class Writer : IFormatWriter
        {
            MemoryStream _stream;
            StringBuilder _stringBuffer;

            public Writer()
            {
                _stream = new MemoryStream();
            }

            public byte[] ToBytes()
            {
                return _stream.ToArray();
            }

            public void WriteTo(Stream output)
            {
                _stream.WriteTo(output);
            }

            void WriteCborByte(byte b)
            {
                _stream.WriteByte(b);
            }

            void WriteCborBytes(byte[] bytes)
            {
                _stream.Write(bytes, 0, bytes.Length);
            }

            void WriteTypeAndValue(byte majorType, ulong value)
            {
                byte mt = (byte)(majorType << 5);
                if (value < 24)
                {
                    WriteCborByte((byte)(mt | (byte)value));
                }
                else if (value <= byte.MaxValue)
                {
                    WriteCborByte((byte)(mt | AdditionalInfoOneByte));
                    WriteCborByte((byte)value);
                }
                else if (value <= ushort.MaxValue)
                {
                    WriteCborByte((byte)(mt | AdditionalInfoTwoBytes));
                    WriteCborByte((byte)(value >> 8));
                    WriteCborByte((byte)value);
                }
                else if (value <= uint.MaxValue)
                {
                    WriteCborByte((byte)(mt | AdditionalInfoFourBytes));
                    WriteCborByte((byte)(value >> 24));
                    WriteCborByte((byte)(value >> 16));
                    WriteCborByte((byte)(value >> 8));
                    WriteCborByte((byte)value);
                }
                else
                {
                    WriteCborByte((byte)(mt | AdditionalInfoEightBytes));
                    for (int i = 56; i >= 0; i -= 8)
                        WriteCborByte((byte)(value >> i));
                }
            }

            void WriteTextString(string str)
            {
                var bytes = Encoding.UTF8.GetBytes(str);
                WriteTypeAndValue(MajorTypeTextString, (ulong)bytes.Length);
                WriteCborBytes(bytes);
            }

            public void WriteObjectStart()
            {
                WriteCborByte((byte)((MajorTypeMap << 5) | AdditionalInfoIndefinite));
            }

            public void WriteObjectEnd()
            {
                WriteCborByte(CborBreak);
            }

            public void WriteObject(Action<IFormatWriter> inner)
            {
                WriteObjectStart();
                inner(this);
                WriteObjectEnd();
            }

            public void WriteArrayStart()
            {
                WriteCborByte((byte)((MajorTypeArray << 5) | AdditionalInfoIndefinite));
            }

            public void WriteArrayEnd()
            {
                WriteCborByte(CborBreak);
            }

            public void WritePropertyStart(string name)
            {
                WriteTextString(name);
            }

            public void WritePropertyStart(int id)
            {
                WriteTextString(id.ToString());
            }

            public void WritePropertyEnd()
            {
            }

            public void WritePropertyNameStart()
            {
                _stringBuffer = new StringBuilder();
            }

            public void WritePropertyNameEnd()
            {
                WriteTextString(_stringBuffer.ToString());
                _stringBuffer = null;
            }

            public void WritePropertyNameInner(string str)
            {
                _stringBuffer.Append(str);
            }

            public void WriteProperty(string name, Action<IFormatWriter> inner)
            {
                WritePropertyStart(name);
                inner(this);
                WritePropertyEnd();
            }

            public void WriteProperty(int id, Action<IFormatWriter> inner)
            {
                WritePropertyStart(id);
                inner(this);
                WritePropertyEnd();
            }

            public void WriteProperty(string name, string content)
            {
                WritePropertyStart(name);
                Write(content, escape: true);
                WritePropertyEnd();
            }

            public void WriteProperty(string name, int content)
            {
                WritePropertyStart(name);
                Write(content);
                WritePropertyEnd();
            }

            public void WriteProperty(string name, bool content)
            {
                WritePropertyStart(name);
                Write(content);
                WritePropertyEnd();
            }

            public void Write(int i)
            {
                if (i >= 0)
                {
                    WriteTypeAndValue(MajorTypeUnsignedInt, (ulong)i);
                }
                else
                {
                    WriteTypeAndValue(MajorTypeNegativeInt, (ulong)(-1L - i));
                }
            }

            public void Write(float f)
            {
                WriteCborByte(CborFloat32);
                var bytes = BitConverter.GetBytes(f);
                if (BitConverter.IsLittleEndian)
                    Array.Reverse(bytes);
                WriteCborBytes(bytes);
            }

            public void Write(string str, bool escape = true)
            {
                WriteTextString(str);
            }

            public void Write(bool b)
            {
                WriteCborByte(b ? CborTrue : CborFalse);
            }

            public void WriteNull()
            {
                WriteCborByte(CborNull);
            }

            public void WriteStringStart()
            {
                _stringBuffer = new StringBuilder();
            }

            public void WriteStringEnd()
            {
                WriteTextString(_stringBuffer.ToString());
                _stringBuffer = null;
            }

            public void WriteStringInner(string str, bool escape = true)
            {
                _stringBuffer.Append(str);
            }

            public override string ToString()
            {
                return Convert.ToBase64String(ToBytes());
            }
        }
    }
}
