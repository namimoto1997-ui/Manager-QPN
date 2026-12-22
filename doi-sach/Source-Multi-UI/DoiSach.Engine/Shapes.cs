using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace DoiSach.Engine
{
    /// <summary>Geometry + text helpers over a slide's p:spTree.</summary>
    public sealed class Shape
    {
        public XElement El;
        public string Kind; // sp, pic, grpSp, graphicFrame, cxnSp
        public XElement Xfrm;
        public long X, Y, Cx, Cy;
        public bool HasGeom;
        public string Text = "";
        public long Right => X + Cx;
        public long Bottom => Y + Cy;
        public double Area => (double)Cx * Cy;
        public string Name => (string)El.Descendants().FirstOrDefault(e => e.Name.LocalName == "cNvPr")?.Attribute("name") ?? "";

        public const double Emu = 360000.0;
        public static long Cm(double cm) => (long)Math.Round(cm * Emu);

        public static Shape From(XElement el)
        {
            var s = new Shape { El = el, Kind = el.Name.LocalName };
            XElement x = null;
            switch (s.Kind)
            {
                case "sp": case "pic": case "cxnSp": x = el.Element(Ns.P + "spPr")?.Element(Ns.A + "xfrm"); break;
                case "grpSp": x = el.Element(Ns.P + "grpSpPr")?.Element(Ns.A + "xfrm"); break;
                case "graphicFrame": x = el.Element(Ns.P + "xfrm"); break;
            }
            s.Xfrm = x;
            var off = x?.Element(Ns.A + "off"); var ext = x?.Element(Ns.A + "ext");
            if (off != null && ext != null)
            {
                s.HasGeom = true;
                s.X = (long)off.Attribute("x"); s.Y = (long)off.Attribute("y");
                s.Cx = (long)ext.Attribute("cx"); s.Cy = (long)ext.Attribute("cy");
            }
            s.Text = TextOf(el);
            return s;
        }

        public void SetGeom(long x, long y, long cx, long cy)
        {
            if (Xfrm == null) return;
            X = x; Y = y; Cx = Math.Max(0, cx); Cy = Math.Max(0, cy);
            Xfrm.Element(Ns.A + "off").SetAttributeValue("x", X);
            Xfrm.Element(Ns.A + "off").SetAttributeValue("y", Y);
            Xfrm.Element(Ns.A + "ext").SetAttributeValue("cx", Cx);
            Xfrm.Element(Ns.A + "ext").SetAttributeValue("cy", Cy);
        }

        public static string TextOf(XElement el)
        {
            var paras = el.Descendants(Ns.A + "p").Select(p => string.Concat(p.Descendants(Ns.A + "t").Select(t => t.Value)));
            return string.Join("\n", paras).Trim();
        }

        public static List<Shape> TopLevel(XDocument slide)
        {
            var tree = SpTree(slide);
            return tree == null ? new List<Shape>() : tree.Elements().Where(IsShapeEl).Select(From).ToList();
        }

        public static XElement SpTree(XDocument slide) => slide.Root.Element(Ns.P + "cSld")?.Element(Ns.P + "spTree");

        public static bool IsShapeEl(XElement e)
        {
            var n = e.Name.LocalName;
            return e.Name.Namespace == Ns.P && (n == "sp" || n == "pic" || n == "grpSp" || n == "graphicFrame" || n == "cxnSp");
        }

        /// <summary>Text shapes inside groups too (for checking "Trước/Sau" captions).</summary>
        public static IEnumerable<XElement> AllSp(XDocument slide) => slide.Descendants(Ns.P + "sp");
    }

    public static class Txt
    {
        public static string Norm(string s) => (s ?? "").Normalize(NormalizationForm.FormC);
        public static string Up(string s)
        {
            var t = Norm(s).ToUpperInvariant().Replace('\u00A0', ' ');
            return System.Text.RegularExpressions.Regex.Replace(t, @"\s+", " ").Trim();
        }
        public static string Low(string s) => Norm(s).ToLowerInvariant();
        public static bool Has(string hay, string needle) => !string.IsNullOrEmpty(needle) && Up(hay).Contains(Up(needle));
    }

    /// <summary>Run-property editing that respects the CT_TextCharacterProperties child order.</summary>
    public static class RunProps
    {
        static readonly string[] Order = { "ln", "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill", "effectLst", "effectDag", "highlight", "uLnTx", "uLn", "uFillTx", "uFill", "latin", "ea", "cs", "sym", "hlinkClick", "hlinkMouseOver", "rtl", "extLst" };
        static readonly HashSet<string> Fills = new HashSet<string> { "noFill", "solidFill", "gradFill", "blipFill", "pattFill", "grpFill" };

        static void Insert(XElement rPr, XElement child)
        {
            int idx = Array.IndexOf(Order, child.Name.LocalName);
            var after = rPr.Elements().LastOrDefault(e => Array.IndexOf(Order, e.Name.LocalName) >= 0 && Array.IndexOf(Order, e.Name.LocalName) < idx);
            if (after != null) after.AddAfterSelf(child); else rPr.AddFirst(child);
        }

        public static void SetColor(XElement rPr, string hex)
        {
            foreach (var f in rPr.Elements().Where(e => Fills.Contains(e.Name.LocalName)).ToList()) f.Remove();
            if (hex == null) return;
            Insert(rPr, new XElement(Ns.A + "solidFill", new XElement(Ns.A + "srgbClr", new XAttribute("val", hex.ToUpperInvariant()))));
        }

        public static void SetFont(XElement rPr, string face)
        {
            if (string.IsNullOrEmpty(face)) return;
            foreach (var tag in new[] { "latin", "cs" })
            {
                var e = rPr.Element(Ns.A + tag);
                if (e != null) e.SetAttributeValue("typeface", face);
                else Insert(rPr, new XElement(Ns.A + tag, new XAttribute("typeface", face)));
            }
            var ea = rPr.Element(Ns.A + "ea");
            if (ea != null) ea.SetAttributeValue("typeface", face);
        }

        public static void Set(XElement rPr, string font, double size, bool? bold, string color)
        {
            if (size > 0) rPr.SetAttributeValue("sz", (int)Math.Round(size * 100));
            if (bold.HasValue) rPr.SetAttributeValue("b", bold.Value ? "1" : "0");
            if (color != null) SetColor(rPr, color);
            SetFont(rPr, font);
        }

        public static XElement TemplateOf(XElement txBody)
        {
            var r = txBody.Descendants(Ns.A + "r").FirstOrDefault(x => x.Element(Ns.A + "rPr") != null && !string.IsNullOrWhiteSpace(string.Concat(x.Elements(Ns.A + "t").Select(t => t.Value))));
            var rPr = r?.Element(Ns.A + "rPr") ?? txBody.Descendants(Ns.A + "endParaRPr").FirstOrDefault();
            var clone = rPr != null ? new XElement(rPr) : new XElement(Ns.A + "rPr", new XAttribute("lang", "vi-VN"));
            clone.Name = Ns.A + "rPr";
            return clone;
        }

        public static XElement Run(XElement rPrTemplate, string text)
        {
            text = System.Text.RegularExpressions.Regex.Replace(text ?? "", @"[\x00-\x08\x0B\x0C\x0E-\x1F]", " ");
            var t = new XElement(Ns.A + "t", text);
            if (text.StartsWith(" ") || text.EndsWith(" ")) t.SetAttributeValue(XNamespace.Xml + "space", "preserve");
            return new XElement(Ns.A + "r", new XElement(rPrTemplate), t);
        }

        /// <summary>Replace all paragraphs of a shape's txBody with the given lines, keeping the first paragraph's pPr and run style.</summary>
        public static void ReplaceText(XElement shapeEl, IList<string> lines, string font, double size, bool? bold, string color)
        {
            var tx = shapeEl.Element(Ns.P + "txBody");
            if (tx == null) return;
            var paras = tx.Elements(Ns.A + "p").ToList();
            var firstWithText = paras.FirstOrDefault(p => p.Descendants(Ns.A + "t").Any(t => t.Value.Trim().Length > 0)) ?? paras.FirstOrDefault();
            var pPr = firstWithText?.Element(Ns.A + "pPr");
            var tpl = TemplateOf(tx);
            Set(tpl, font, size, bold, color);
            var insertAfter = paras.Count > 0 ? paras[0].PreviousNode : null;
            foreach (var p in paras) p.Remove();
            var anchor = tx.Elements().LastOrDefault(e => e.Name == Ns.A + "bodyPr" || e.Name == Ns.A + "lstStyle");
            var newParas = lines.Select(line =>
            {
                var p = new XElement(Ns.A + "p");
                if (pPr != null) p.Add(new XElement(pPr));
                p.Add(Run(tpl, line));
                return p;
            }).ToList();
            if (anchor != null) anchor.AddAfterSelf(newParas); else tx.Add(newParas);
        }

        /// <summary>Apply font/size/color to every run of a shape (keeps the text).</summary>
        public static void StyleAll(XElement shapeEl, string font, double size, bool? bold, string color)
        {
            foreach (var r in shapeEl.Descendants(Ns.A + "r"))
            {
                var rPr = r.Element(Ns.A + "rPr");
                if (rPr == null) { rPr = new XElement(Ns.A + "rPr", new XAttribute("lang", "vi-VN")); r.AddFirst(rPr); }
                Set(rPr, font, size, bold, color);
            }
        }

        public static string Pt(double v) => v.ToString("0.#", CultureInfo.InvariantCulture);
    }
}
