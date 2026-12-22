using System;
using System.IO;
using DoiSach.Engine;
using Xunit;

namespace DoiSach.Tests
{
    public class SaveLocationTests
    {
        [Fact]
        public void Config_RoundTripJson_AndHandlesInvalidOrMissingKeys()
        {
            var cfg = new SaveLocationConfig
            {
                Enabled = true,
                RootDir = @"D:\Output\DoiSach",
                FolderStructure = SaveLocationConfig.StructMonthModel,
                CustomPattern = @"{yyyy}\{model}",
                ModelMode = SaveLocationConfig.ModelModeBase,
                MonthFormat = "Thang MM-yyyy",
                MonthSource = SaveLocationConfig.MonthSourceToday,
                FallbackModelFolder = "Khong-ro",
                DirectSave = true,
            };

            var json = MiniJson.Serialize(cfg.ToDict());
            var loaded = SaveLocationConfig.FromJson(json);

            Assert.True(loaded.Enabled);
            Assert.Equal(@"D:\Output\DoiSach", loaded.RootDir);
            Assert.Equal(SaveLocationConfig.StructMonthModel, loaded.FolderStructure);
            Assert.Equal(@"{yyyy}\{model}", loaded.CustomPattern);
            Assert.Equal(SaveLocationConfig.ModelModeBase, loaded.ModelMode);
            Assert.Equal("Thang MM-yyyy", loaded.MonthFormat);
            Assert.Equal(SaveLocationConfig.MonthSourceToday, loaded.MonthSource);
            Assert.Equal("Khong-ro", loaded.FallbackModelFolder);
            Assert.True(loaded.DirectSave);

            var bad = SaveLocationConfig.FromJson("{not-valid-json");
            Assert.False(bad.Enabled);
            Assert.Equal(SaveLocationConfig.StructModelMonth, bad.FolderStructure);

            var partial = SaveLocationConfig.FromJson("{\"enabled\":true,\"folderStructure\":\"invalid_val\",\"modelMode\":\"unknown\"}");
            Assert.True(partial.Enabled);
            Assert.Equal(SaveLocationConfig.StructModelMonth, partial.FolderStructure);
            Assert.Equal(SaveLocationConfig.ModelModeFull, partial.ModelMode);
        }

        [Fact]
        public void Store_SaveAndLoad_OnTempDirectory()
        {
            var dir = Path.Combine(Path.GetTempPath(), "ds-saveloc-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(dir);
            try
            {
                var store = new SaveLocationStore(dir);
                Assert.False(store.Load().Enabled);

                var cfg = new SaveLocationConfig
                {
                    Enabled = true,
                    RootDir = @"C:\Archive",
                    FolderStructure = SaveLocationConfig.StructModelMonth,
                    MonthFormat = "Tháng MM-yyyy",
                    DirectSave = true,
                };
                store.Save(cfg);
                Assert.True(File.Exists(store.FilePath));

                var loaded = store.Load();
                Assert.True(loaded.Enabled);
                Assert.Equal(@"C:\Archive", loaded.RootDir);
                Assert.Equal("Tháng MM-yyyy", loaded.MonthFormat);
                Assert.True(loaded.DirectSave);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Fact]
        public void Resolve_WhenDisabled_KeepsFlatFallbackDirectory()
        {
            var cfg = new SaveLocationConfig { Enabled = false, RootDir = @"D:\ShouldBeIgnored" };
            var res = SaveLocationResolver.Resolve(
                cfg,
                @"C:\Work\Input",
                @"C:\Work\Input\orig.pptx",
                "output.pptx",
                new QpnData { BaseModel = "A185", Item = "Front", OccurDate = "15/11/2026" });

            Assert.False(res.Enabled);
            Assert.Equal(@"C:\Work\Input", res.TargetDirectory);
            Assert.Equal("", res.RelativeSubfolder);
            Assert.Equal(@"C:\Work\Input\output.pptx", res.FullPath);
        }

        [Theory]
        [InlineData(SaveLocationConfig.StructModelMonth, null, @"A185 Front\2026-11")]
        [InlineData(SaveLocationConfig.StructMonthModel, null, @"2026-11\A185 Front")]
        [InlineData(SaveLocationConfig.StructModelOnly, null, @"A185 Front")]
        [InlineData(SaveLocationConfig.StructMonthOnly, null, @"2026-11")]
        [InlineData(SaveLocationConfig.StructCustom, @"{model}\{yyyy}\{month}", @"A185 Front\2026\2026-11")]
        [InlineData(SaveLocationConfig.StructCustom, @"{baseModel}\T{mm}", @"A185\T11")]
        public void Resolve_FolderStructures_ProduceExpectedSubfolders(string structure, string customPattern, string expectedRel)
        {
            var cfg = new SaveLocationConfig
            {
                Enabled = true,
                RootDir = @"D:\Archive",
                FolderStructure = structure,
                CustomPattern = customPattern ?? @"{model}\{month}",
                MonthFormat = "yyyy-MM",
            };
            var qpn = new QpnData { BaseModel = "A185", Item = "Front", OccurDate = "15/11/2026" };
            var res = SaveLocationResolver.Resolve(cfg, @"C:\Work", @"C:\Work\orig.pptx", "out.pptx", qpn);

            Assert.Equal(expectedRel, res.RelativeSubfolder);
            Assert.Equal(Path.Combine(@"D:\Archive", expectedRel), res.TargetDirectory);
            Assert.Equal(Path.Combine(@"D:\Archive", expectedRel, "out.pptx"), res.FullPath);
        }

        [Fact]
        public void Resolve_ModelMode_Override_AndFallback()
        {
            var qpn = new QpnData { BaseModel = "A185", Item = "Front", OccurDate = "10/12/2026" };

            var fullCfg = new SaveLocationConfig { Enabled = true, RootDir = @"D:\Out", ModelMode = SaveLocationConfig.ModelModeFull, FolderStructure = SaveLocationConfig.StructModelOnly };
            var baseCfg = new SaveLocationConfig { Enabled = true, RootDir = @"D:\Out", ModelMode = SaveLocationConfig.ModelModeBase, FolderStructure = SaveLocationConfig.StructModelOnly };

            Assert.Equal("A185 Front", SaveLocationResolver.Resolve(fullCfg, "", @"C:\a.pptx", "b.pptx", qpn).ModelFolder);
            Assert.Equal("A185", SaveLocationResolver.Resolve(baseCfg, "", @"C:\a.pptx", "b.pptx", qpn).ModelFolder);

            Assert.Equal("DX935 KEY MODULE", SaveLocationResolver.Resolve(fullCfg, "", @"C:\a.pptx", "b.pptx", qpn, "DX935 KEY MODULE").ModelFolder);
            Assert.Equal("DX935", SaveLocationResolver.Resolve(baseCfg, "", @"C:\a.pptx", "b.pptx", qpn, "DX935 KEY MODULE").ModelFolder);

            var noModel = new SaveLocationConfig { Enabled = true, RootDir = @"D:\Out", FallbackModelFolder = "Chua-ro-model", FolderStructure = SaveLocationConfig.StructModelOnly };
            Assert.Equal("Chua-ro-model", SaveLocationResolver.Resolve(noModel, "", @"C:\a.pptx", "b.pptx", null).ModelFolder);
        }

        [Theory]
        [InlineData("yyyy-MM", new[] { "2026-11" })]
        [InlineData("MM-yyyy", new[] { "11-2026" })]
        [InlineData("Thang MM-yyyy", new[] { "Thang 11-2026" })]
        [InlineData("Tháng MM", new[] { "Tháng 11" })]
        [InlineData("TMM-yyyy", new[] { "T11-2026" })]
        [InlineData(@"yyyy\Thang MM", new[] { "2026", "Thang 11" })]
        public void FormatMonthSegments_DoesNotCorruptVietnameseText(string format, string[] expected)
        {
            var dt = new DateTime(2026, 11, 15);
            var segs = SaveLocationResolver.FormatMonthSegments(dt, format);
            Assert.Equal(expected, segs);
        }

        [Fact]
        public void ResolveDate_MonthSource_OccurOrToday_Vs_Today()
        {
            var today = new DateTime(2026, 12, 17);

            var dt1 = SaveLocationResolver.ResolveDate("15/11/2026", today, SaveLocationConfig.MonthSourceOccurOrToday, out var used1);
            Assert.True(used1);
            Assert.Equal(new DateTime(2026, 11, 15), dt1);

            var dt2 = SaveLocationResolver.ResolveDate("", today, SaveLocationConfig.MonthSourceOccurOrToday, out var used2);
            Assert.False(used2);
            Assert.Equal(today, dt2);

            var dt3 = SaveLocationResolver.ResolveDate("15/11/2026", today, SaveLocationConfig.MonthSourceToday, out var used3);
            Assert.False(used3);
            Assert.Equal(today, dt3);

            var cfg = new SaveLocationConfig
            {
                Enabled = true,
                RootDir = @"D:\Archive",
                FolderStructure = SaveLocationConfig.StructModelMonth,
                MonthFormat = "yyyy-MM",
                MonthSource = SaveLocationConfig.MonthSourceOccurOrToday,
            };
            var qpn = new QpnData { BaseModel = "A185", Item = "Front", OccurDate = "15/11/2026" };
            var overridden = SaveLocationResolver.Resolve(cfg, "", @"C:\a.pptx", "out.pptx", qpn, null, today, true, "03/10/2026");
            Assert.Equal("2026-10", overridden.MonthFolder);
            Assert.Equal(@"A185 Front\2026-10", overridden.RelativeSubfolder);
        }

        [Fact]
        public void SanitizeSegment_StripsInvalidCharsDotsTraversalAndReservedNames()
        {
            Assert.Equal("A185 Front", SaveLocationResolver.SanitizeSegment("A185:Front*/?\"<>|"));
            Assert.Equal("A185", SaveLocationResolver.SanitizeSegment("  ..A185..  "));
            Assert.Equal("", SaveLocationResolver.SanitizeSegment(".."));
            Assert.Equal("", SaveLocationResolver.SanitizeSegment("."));
            Assert.Equal("CON_", SaveLocationResolver.SanitizeSegment("CON"));
            Assert.Equal("nul_", SaveLocationResolver.SanitizeSegment("nul"));
        }

        [Fact]
        public void Resolve_AvoidsOverwriteAndAddsIncrementSuffix()
        {
            var dir = Path.Combine(Path.GetTempPath(), "ds-dup-" + Guid.NewGuid().ToString("N"));
            var sub = Path.Combine(dir, "A185 Front", "2026-12");
            Directory.CreateDirectory(sub);
            try
            {
                var orig = Path.Combine(sub, "report.pptx");
                File.WriteAllText(orig, "orig");
                var existing = Path.Combine(sub, "output.pptx");
                File.WriteAllText(existing, "existing");

                var cfg = new SaveLocationConfig
                {
                    Enabled = true,
                    RootDir = dir,
                    FolderStructure = SaveLocationConfig.StructModelMonth,
                    MonthFormat = "yyyy-MM",
                };
                var qpn = new QpnData { BaseModel = "A185", Item = "Front", OccurDate = "17/12/2026" };

                var r1 = SaveLocationResolver.Resolve(cfg, dir, orig, "output.pptx", qpn);
                Assert.Equal(Path.Combine(sub, "output (2).pptx"), r1.FullPath);

                var r2 = SaveLocationResolver.Resolve(cfg, dir, orig, "report.pptx", qpn);
                Assert.Equal(Path.Combine(sub, "report (2).pptx"), r2.FullPath);
            }
            finally
            {
                try { Directory.Delete(dir, true); } catch { }
            }
        }

        [Fact]
        public void CreateAndCleanupDirectories_OnlyDeletesNewlyCreatedEmptyDirs()
        {
            var root = Path.Combine(Path.GetTempPath(), "ds-cleanup-" + Guid.NewGuid().ToString("N"));
            var existingParent = Path.Combine(root, "A185 Front");
            Directory.CreateDirectory(existingParent);
            var target = Path.Combine(existingParent, "2026-12", "Sub");
            try
            {
                var created = SaveLocationResolver.CreateMissingDirectories(target);
                Assert.Equal(2, created.Count);
                Assert.True(Directory.Exists(target));

                SaveLocationResolver.CleanupEmptyDirectories(created);
                Assert.False(Directory.Exists(Path.Combine(existingParent, "2026-12")));
                Assert.True(Directory.Exists(existingParent));

                var created2 = SaveLocationResolver.CreateMissingDirectories(target);
                File.WriteAllText(Path.Combine(target, "keep.txt"), "data");
                SaveLocationResolver.CleanupEmptyDirectories(created2);
                Assert.True(Directory.Exists(target));
            }
            finally
            {
                try { Directory.Delete(root, true); } catch { }
            }
        }
    }
}
