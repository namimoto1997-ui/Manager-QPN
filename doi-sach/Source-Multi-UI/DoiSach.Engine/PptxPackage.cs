using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Xml.Linq;

namespace DoiSach.Engine
{
    public static class Ns
    {
        public static readonly XNamespace A = "http://schemas.openxmlformats.org/drawingml/2006/main";
        public static readonly XNamespace P = "http://schemas.openxmlformats.org/presentationml/2006/main";
        public static readonly XNamespace R = "http://schemas.openxmlformats.org/officeDocument/2006/relationships";
        public static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";
        public static readonly XNamespace Ct = "http://schemas.openxmlformats.org/package/2006/content-types";
        public static readonly XNamespace P14 = "http://schemas.microsoft.com/office/powerpoint/2010/main";
        public static readonly XNamespace Ep = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";
        public const string SlideRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/slide";
        public const string NotesRelType = "http://schemas.openxmlformats.org/officeDocument/2006/relationships/notesSlide";
    }

    /// <summary>A .pptx held in memory: raw parts + parsed XML for the parts we touch. Zip only (no System.IO.Packaging / OpenXML SDK).</summary>
    public sealed class PptxPackage
    {
        readonly List<string> _order = new List<string>();
        readonly Dictionary<string, byte[]> _raw = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        readonly Dictionary<string, XDocument> _xml = new Dictionary<string, XDocument>(StringComparer.Ordinal);

        public static PptxPackage Open(string path)
        {
            using (var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
                return Open(fs);
        }

        public static PptxPackage Open(Stream s)
        {
            var p = new PptxPackage();
            using (var zip = new ZipArchive(s, ZipArchiveMode.Read, true))
                foreach (var e in zip.Entries)
                {
                    if (e.FullName.EndsWith("/")) continue;
                    using (var es = e.Open())
                    using (var ms = new MemoryStream())
                    {
                        es.CopyTo(ms);
                        p._order.Add(e.FullName);
                        p._raw[e.FullName] = ms.ToArray();
                    }
                }
            if (!p.Exists("ppt/presentation.xml")) throw new InvalidDataException("Không phải file PowerPoint .pptx hợp lệ (thiếu ppt/presentation.xml).");
            return p;
        }

        /// <summary>Raw bytes of an unparsed part (images); null when missing or already parsed as XML.</summary>
        public byte[] Raw(string part) => !_xml.ContainsKey(part) && _raw.TryGetValue(part, out var b) && b.Length > 0 ? b : null;

        public bool Exists(string part) => _raw.ContainsKey(part) || _xml.ContainsKey(part);

        public XDocument Xml(string part)
        {
            if (_xml.TryGetValue(part, out var d)) return d;
            if (!_raw.TryGetValue(part, out var b)) return null;
            using (var ms = new MemoryStream(b)) d = XDocument.Load(ms, LoadOptions.PreserveWhitespace);
            _xml[part] = d;
            return d;
        }

        public void SetXml(string part, XDocument d)
        {
            if (!_raw.ContainsKey(part) && !_order.Contains(part)) _order.Add(part);
            _xml[part] = d;
            _raw[part] = new byte[0];
        }

        public void Remove(string part)
        {
            _raw.Remove(part); _xml.Remove(part); _order.Remove(part);
        }

        public static string RelsPathOf(string part)
        {
            int i = part.LastIndexOf('/');
            return part.Substring(0, i + 1) + "_rels/" + part.Substring(i + 1) + ".rels";
        }

        /// <summary>Resolve a relationship target relative to the source part.</summary>
        public static string Resolve(string sourcePart, string target)
        {
            if (target.StartsWith("/")) return target.TrimStart('/');
            var baseDir = sourcePart.Contains("/") ? sourcePart.Substring(0, sourcePart.LastIndexOf('/')) : "";
            var stack = new List<string>(baseDir.Length == 0 ? new string[0] : baseDir.Split('/'));
            foreach (var seg in target.Split('/'))
            {
                if (seg == "..") { if (stack.Count > 0) stack.RemoveAt(stack.Count - 1); }
                else if (seg != "." && seg.Length > 0) stack.Add(seg);
            }
            return string.Join("/", stack);
        }

        public XDocument Rels(string part, bool create = false)
        {
            var rp = RelsPathOf(part);
            var d = Xml(rp);
            if (d == null && create)
            {
                d = new XDocument(new XElement(Ns.Rel + "Relationships"));
                SetXml(rp, d);
            }
            return d;
        }

        /// <summary>Slide parts in presentation order (p:sldIdLst), not storage order.</summary>
        public List<string> SlideParts()
        {
            var pres = Xml("ppt/presentation.xml");
            var rels = Rels("ppt/presentation.xml");
            var map = rels.Root.Elements(Ns.Rel + "Relationship").ToDictionary(x => (string)x.Attribute("Id"), x => (string)x.Attribute("Target"));
            var list = new List<string>();
            var lst = pres.Root.Element(Ns.P + "sldIdLst");
            if (lst == null) return list;
            foreach (var sid in lst.Elements(Ns.P + "sldId"))
            {
                var rid = (string)sid.Attribute(Ns.R + "id");
                if (rid != null && map.TryGetValue(rid, out var t)) list.Add(Resolve("ppt/presentation.xml", t));
            }
            return list;
        }

        public (long cx, long cy) SlideSize()
        {
            var s = Xml("ppt/presentation.xml").Root.Element(Ns.P + "sldSz");
            if (s == null) return (9144000, 5143500);
            return ((long)s.Attribute("cx"), (long)s.Attribute("cy"));
        }

        /// <summary>Remove a slide from the deck: sldIdLst, sections, rels, its part, its rels and its notes slide.</summary>
        public void DeleteSlide(string slidePart)
        {
            var pres = Xml("ppt/presentation.xml");
            var prels = Rels("ppt/presentation.xml");
            var rel = prels.Root.Elements(Ns.Rel + "Relationship").FirstOrDefault(x => Resolve("ppt/presentation.xml", (string)x.Attribute("Target")) == slidePart);
            if (rel == null) return;
            var rid = (string)rel.Attribute("Id");
            var sid = pres.Root.Element(Ns.P + "sldIdLst")?.Elements(Ns.P + "sldId").FirstOrDefault(x => (string)x.Attribute(Ns.R + "id") == rid);
            var numericId = (string)sid?.Attribute("id");
            sid?.Remove();
            rel.Remove();
            if (numericId != null)
                foreach (var e in pres.Root.Descendants(Ns.P14 + "sldId").Where(x => (string)x.Attribute("id") == numericId).ToList()) e.Remove();
            var srels = Rels(slidePart);
            if (srels != null)
                foreach (var r in srels.Root.Elements(Ns.Rel + "Relationship").Where(x => (string)x.Attribute("Type") == Ns.NotesRelType))
                {
                    var notes = Resolve(slidePart, (string)r.Attribute("Target"));
                    Remove(notes); Remove(RelsPathOf(notes)); RemoveOverride(notes);
                }
            Remove(slidePart); Remove(RelsPathOf(slidePart)); RemoveOverride(slidePart);
            var app = Xml("docProps/app.xml");
            var slides = app?.Root.Element(Ns.Ep + "Slides");
            if (slides != null && int.TryParse(slides.Value, out var n) && n > 0) slides.Value = (n - 1).ToString();
        }

        void RemoveOverride(string part)
        {
            var ct = Xml("[Content_Types].xml");
            foreach (var o in ct.Root.Elements(Ns.Ct + "Override").Where(x => ((string)x.Attribute("PartName")).TrimStart('/') == part).ToList()) o.Remove();
        }

        public void Save(string path)
        {
            var dir = Path.GetDirectoryName(Path.GetFullPath(path));
            var tmp = Path.Combine(dir, "." + Path.GetFileName(path) + ".tmp");
            using (var fs = new FileStream(tmp, FileMode.Create, FileAccess.Write))
                Save(fs);
            if (File.Exists(path)) File.Delete(path);
            File.Move(tmp, path);
        }

        public void Save(Stream s)
        {
            using (var zip = new ZipArchive(s, ZipArchiveMode.Create, true))
            {
                var ordered = _order.Where(x => x == "[Content_Types].xml").Concat(_order.Where(x => x != "[Content_Types].xml"));
                foreach (var name in ordered)
                {
                    var e = zip.CreateEntry(name, IsMedia(name) ? CompressionLevel.NoCompression : CompressionLevel.Optimal);
                    using (var es = e.Open())
                    {
                        if (_xml.TryGetValue(name, out var d))
                        {
                            var settings = new System.Xml.XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = false };
                            using (var w = System.Xml.XmlWriter.Create(es, settings)) d.Save(w);
                        }
                        else
                        {
                            var b = _raw[name];
                            es.Write(b, 0, b.Length);
                        }
                    }
                }
            }
        }

        static bool IsMedia(string n)
        {
            var ext = Path.GetExtension(n).ToLowerInvariant();
            return ext == ".png" || ext == ".jpg" || ext == ".jpeg" || ext == ".gif" || ext == ".mp4" || ext == ".wdp";
        }
    }
}
