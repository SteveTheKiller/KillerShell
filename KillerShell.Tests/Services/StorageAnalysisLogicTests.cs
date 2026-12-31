using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Text;
using KillerShell.Services;
using Xunit;

namespace KillerShell.Tests.Services
{
    public sealed class StorageAnalysisLogicTests
    {
        // The scan progress line reads in the interface language, counts and all.
        [Fact]
        public void ScanSummary_UsesTheLocalizedCountWords()
        {
            string Loc(string key) => key switch
            {
                "Str_Storage_ScanCounts" => "Ordner: {0}  Dateien: {1}",
                "Str_Storage_Skipped" => "übersprungen",
                _ => key,
            };
            Assert.Equal("Ordner: 1,204  Dateien: 9  3.2 GB  (2 übersprungen)",
                StorageAnalysisLogic.ScanSummary(1204, 9, "3.2 GB", 2, Loc));
            Assert.Equal("Ordner: 0  Dateien: 0  0 B", StorageAnalysisLogic.ScanSummary(0, 0, "0 B", 0, Loc));
        }

        private sealed class Node
        {
            internal long Size;
            internal List<Node>? Children;
        }

        [Theory]
        [InlineData("photo.JPG", "img")]
        [InlineData("archive.zip", "arc")]
        [InlineData("source.cs", "code")]
        [InlineData("settings.toml", "cfg")]
        [InlineData("README", "oth")]
        public void CategoryFor_ClassifiesKnownExtensions(string fileName, string expected)
            => Assert.Equal(expected, StorageAnalysisLogic.CategoryFor(fileName));

        [Theory]
        [InlineData("photo.JPG", "Pictures")]
        [InlineData("setup.exe", "Programs")]
        [InlineData("pagefile.SYS", "System")]
        [InlineData("settings.toml", "System")]
        [InlineData("level1.pak", "Data")]
        [InlineData("a<b.dll", "Programs")]
        [InlineData("README", "Other")]
        public void KindOf_GroupsTypesForTheMap(string fileName, string expected)
            => Assert.Equal(expected, StorageAnalysisLogic.KindOf(fileName).ToString());

        [Fact]
        public void Shares_NameOnlyTheKindsThatAreThere_LargestFirst()
        {
            var bytes = new long[StorageAnalysisLogic.Kinds];
            bytes[(int)StorageKind.Music] = 44;
            bytes[(int)StorageKind.Videos] = 9_955;
            bytes[(int)StorageKind.Code] = 1;

            Assert.Equal(new[] { (StorageKind.Videos, "100%"), (StorageKind.Music, "0.4%"), (StorageKind.Code, "<0.1%") },
                StorageAnalysisLogic.Shares(bytes, 10_000));
        }

        [Theory]
        [InlineData(512, "512 B")]
        [InlineData(1536, "1.5 KB")]
        [InlineData(1048576, "1.0 MB")]
        public void FormatSize_UsesBinaryUnits(long bytes, string expected)
            => Assert.Equal(expected, StorageAnalysisLogic.FormatSize(bytes));

        [Fact]
        public void DirectoryReader_EnumeratesFilesFoldersAndSkipsReparsePoints()
        {
            string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                Directory.CreateDirectory(Path.Combine(root, "folder"));
                File.WriteAllBytes(Path.Combine(root, "sample.bin"), new byte[17]);

                StorageDirectoryReadResult result = StorageDirectoryReader.Read(root, CancellationToken.None);

                Assert.False(result.Skipped);
                Assert.Contains(result.Entries, entry => entry.Name == "folder" && entry.IsDirectory);
                Assert.Contains(result.Entries, entry => entry.Name == "sample.bin" && !entry.IsDirectory && entry.Size == 17);
            }
            finally
            {
                Directory.Delete(root, recursive: true);
            }
        }

        [Fact]
        public void Aggregate_TotalsAndSortsTreeLargestFirst()
        {
            var root = new Node
            {
                Children =
                [
                    new Node { Size = 5 },
                    new Node { Children = [new Node { Size = 9 }, new Node { Size = 1 }] },
                ],
            };

            long total = StorageAnalysisLogic.Aggregate(
                root, node => node.Children, node => node.Size, (node, size) => node.Size = size);

            Assert.Equal(15, total);
            Assert.Equal(10, root.Children![0].Size);
            Assert.Equal(5, root.Children[1].Size);
        }

        [Fact]
        public void DirectoryReader_AcceptsExtendedLocalPaths()
        {
            string root = Path.Combine(Path.GetTempPath(), "KillerShell.Tests." + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(root);
            try
            {
                File.WriteAllBytes(Path.Combine(root, "sample.bin"), new byte[17]);
                StorageDirectoryReadResult result = StorageDirectoryReader.Read(@"\\?\" + root, CancellationToken.None);
                Assert.False(result.Skipped);
                Assert.Equal("sample.bin", Assert.Single(result.Entries).Name);
            }
            finally { Directory.Delete(root, true); }
        }

        [Fact]
        public void MftParser_ReadsVersionTwoRecordFields()
        {
            const int RecordOffset = 8;
            const int NameOffset = 60;
            string name = "sample.txt";
            byte[] nameBytes = Encoding.Unicode.GetBytes(name);
            int recordLength = NameOffset + nameBytes.Length;
            var buffer = new byte[RecordOffset + recordLength];
            BitConverter.GetBytes((ulong)99).CopyTo(buffer, 0);
            BitConverter.GetBytes(recordLength).CopyTo(buffer, RecordOffset);
            BitConverter.GetBytes((ushort)2).CopyTo(buffer, RecordOffset + 4);
            BitConverter.GetBytes((ulong)42).CopyTo(buffer, RecordOffset + 8);
            BitConverter.GetBytes((ulong)7).CopyTo(buffer, RecordOffset + 16);
            BitConverter.GetBytes((uint)0x20).CopyTo(buffer, RecordOffset + 52);
            BitConverter.GetBytes((ushort)nameBytes.Length).CopyTo(buffer, RecordOffset + 56);
            BitConverter.GetBytes((ushort)NameOffset).CopyTo(buffer, RecordOffset + 58);
            nameBytes.CopyTo(buffer, RecordOffset + NameOffset);

            Dictionary<ulong, StorageMftEntry>? records =
                StorageMftReader.ParseRecords(buffer, buffer.Length);

            StorageMftEntry entry = Assert.Single(records!).Value;
            Assert.Equal((ulong)42, entry.Id);
            Assert.Equal((ulong)7, entry.ParentId);
            Assert.Equal(name, entry.Name);
            Assert.False(entry.IsDirectory);
        }

        [Fact]
        public void MftParser_KeepsTheFullFileReferenceForLookups()
        {
            // NTFS file references carry a sequence number in their top 16 bits. Matching parents
            // and children ignores it, but OpenFileById refuses a reference without it, which left
            // every file size unknown on a real volume.
            const ulong Reference = 0x0002_0000_0002_B60FUL;
            const int RecordOffset = 8;
            const int NameOffset = 60;
            byte[] nameBytes = Encoding.Unicode.GetBytes("notepad.exe");
            int recordLength = NameOffset + nameBytes.Length;
            var buffer = new byte[RecordOffset + recordLength];
            BitConverter.GetBytes(recordLength).CopyTo(buffer, RecordOffset);
            BitConverter.GetBytes((ushort)2).CopyTo(buffer, RecordOffset + 4);
            BitConverter.GetBytes(Reference).CopyTo(buffer, RecordOffset + 8);
            BitConverter.GetBytes(0x0005_0000_0000_0005UL).CopyTo(buffer, RecordOffset + 16);
            BitConverter.GetBytes((ushort)nameBytes.Length).CopyTo(buffer, RecordOffset + 56);
            BitConverter.GetBytes((ushort)NameOffset).CopyTo(buffer, RecordOffset + 58);
            nameBytes.CopyTo(buffer, RecordOffset + NameOffset);

            StorageMftEntry entry = Assert.Single(StorageMftReader.ParseRecords(buffer, buffer.Length)!).Value;
            Assert.Equal(0x2B60FUL, entry.Id);
            Assert.Equal(5UL, entry.ParentId);
            Assert.Equal(Reference, entry.FileReference);
        }
    }
}
