using System;
using System.Collections.Generic;
using System.Linq;
using System.Xml.Linq;

namespace DoiSach.Engine
{
    /// <summary>Ô chữ (p:sp có txBody) trên 1 slide — dùng cho tab sửa của app Chuẩn hóa Đối sách.</summary>
    public sealed class SlideTextBox
    {
        public string Id, Name, Text;
        public bool InGroup;
    }

    public static class TextEdit
    {
        static XElement Nv(XElement e) => e.Descendants().FirstOrDefault(x => x.Name.LocalName == "cNvPr");

        /// <summary>Mọi ô chữ có chữ trên slide (kể cả trong nhóm), theo thứ tự trong file. Bảng (graphicFrame) không sửa ở đây.</summary>
        public static List<SlideTextBox> TextBoxes(XDocument slide)
        {
            var l = new List<SlideTextBox>();
            if (slide == null) return l;
            foreach (var sp in slide.Descendants(Ns.P + "sp"))
            {
                if (sp.Element(Ns.P + "txBody") == null) continue;
                var t = Shape.TextOf(sp);
                if (string.IsNullOrWhiteSpace(t)) continue;
                l.Add(new SlideTextBox { Id = (string)Nv(sp)?.Attribute("id"), Name = (string)Nv(sp)?.Attribute("name") ?? "", Text = t, InGroup = sp.Parent?.Name == Ns.P + "grpSp" });
            }
            return l;
        }

        /// <summary>Đặt lại chữ của 1 ô chữ (theo cNvPr id). Giữ định dạng đoạn + run đầu tiên; "\n" = đoạn mới. False nếu không thấy ô.</summary>
        public static bool SetText(XDocument slide, string shapeId, string newText)
        {
            var sp = slide?.Descendants(Ns.P + "sp").FirstOrDefault(e => (string)Nv(e)?.Attribute("id") == shapeId);
            var tx = sp?.Element(Ns.P + "txBody");
            if (tx == null) return false;
            var paras = tx.Elements(Ns.A + "p").ToList();
            var first = paras.FirstOrDefault(p => p.Elements(Ns.A + "r").Any()) ?? paras.FirstOrDefault();
            var pPr = first?.Element(Ns.A + "pPr");
            var rPr = first?.Descendants(Ns.A + "r").FirstOrDefault()?.Element(Ns.A + "rPr");
            var endPr = first?.Element(Ns.A + "endParaRPr");
            if (rPr == null && endPr != null) rPr = new XElement(Ns.A + "rPr", endPr.Attributes(), endPr.Elements());
            foreach (var p in paras) p.Remove();
            foreach (var line in (newText ?? "").Replace("\r\n", "\n").Replace("\r", "\n").Split('\n'))
            {
                var p = new XElement(Ns.A + "p");
                if (pPr != null) p.Add(new XElement(pPr));
                if (line.Length > 0)
                {
                    var r = new XElement(Ns.A + "r");
                    if (rPr != null) r.Add(new XElement(rPr));
                    var t = new XElement(Ns.A + "t", line);
                    if (line != line.Trim()) t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
                    r.Add(t); p.Add(r);
                }
                else if (rPr != null) p.Add(new XElement(Ns.A + "endParaRPr", rPr.Attributes(), rPr.Elements()));
                tx.Add(p);
            }
            return true;
        }

        /// <summary>Áp danh sách sửa (part, id, chữ) lên file pptx, ghi ra file khác. Trả về số ô sửa được.</summary>
        public static int Apply(string inPath, string outPath, IEnumerable<(string part, string id, string text)> edits)
        {
            if (string.Equals(System.IO.Path.GetFullPath(inPath), System.IO.Path.GetFullPath(outPath), StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Không được ghi đè file nguồn.");
            var pkg = PptxPackage.Open(inPath);
            int n = 0;
            foreach (var g in edits.GroupBy(e => e.part))
            {
                var doc = pkg.Xml(g.Key);
                if (doc == null) continue;
                foreach (var e in g) if (SetText(doc, e.id, e.text)) n++;
                pkg.SetXml(g.Key, doc);
            }
            pkg.Save(outPath);
            return n;
        }
    }
}
