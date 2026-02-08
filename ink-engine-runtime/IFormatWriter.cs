using System;

namespace Ink.Runtime
{
    public interface IFormatWriter
    {
        void WriteObjectStart();
        void WriteObjectEnd();
        void WriteObject(Action<IFormatWriter> inner);

        void WriteArrayStart();
        void WriteArrayEnd();

        void WritePropertyStart(string name);
        void WritePropertyStart(int id);
        void WritePropertyEnd();

        void WritePropertyNameStart();
        void WritePropertyNameEnd();
        void WritePropertyNameInner(string str);

        void WriteProperty(string name, Action<IFormatWriter> inner);
        void WriteProperty(int id, Action<IFormatWriter> inner);
        void WriteProperty(string name, string content);
        void WriteProperty(string name, int content);
        void WriteProperty(string name, bool content);

        void Write(int i);
        void Write(float f);
        void Write(string str, bool escape = true);
        void Write(bool b);
        void WriteNull();

        void WriteStringStart();
        void WriteStringEnd();
        void WriteStringInner(string str, bool escape = true);
    }
}
