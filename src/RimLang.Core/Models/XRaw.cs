using System.Xml;
using System.Xml.Linq;

namespace RimLang.Core.Models;

// Класс позволяет вписывать специальные символы в XML «как есть», без экранирования
internal sealed class XRaw : XText
{
    public XRaw(string text) : base(text) { }
    public XRaw(XText text) : base(text) { }

    public override void WriteTo(XmlWriter writer)
    {
        writer.WriteRaw(Value);
    }
}
