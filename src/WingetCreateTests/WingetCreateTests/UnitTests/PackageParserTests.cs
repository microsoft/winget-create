// Copyright (c) Microsoft. All rights reserved.
// Licensed under the MIT license.

namespace Microsoft.WingetCreateUnitTests
{
    using System;
    using System.Collections.Generic;
    using System.IO;
    using System.IO.Compression;
    using System.Linq;
    using System.Net;
    using System.Net.Http;
    using System.Threading;
    using System.Threading.Tasks;
    using AutoMapper;
    using Microsoft.Extensions.Logging.Abstractions;
    using Microsoft.WingetCreateCore;
    using Microsoft.WingetCreateCore.Common;
    using Microsoft.WingetCreateCore.Common.Exceptions;
    using Microsoft.WingetCreateCore.Models;
    using Microsoft.WingetCreateCore.Models.Installer;
    using Microsoft.WingetCreateTests;
    using Moq;
    using Moq.Protected;
    using NUnit.Framework;
    using NUnit.Framework.Legacy;

    /// <summary>
    /// Unit tests to verify downloading installers and parsing the package file.
    /// </summary>
    public class PackageParserTests
    {
        /// <summary>
        /// One-time function that runs at the beginning of this test class.
        /// </summary>
        [OneTimeSetUp]
        public void Setup()
        {
            TestUtils.InitializeMockDownload();
        }

        /// <summary>
        /// One-time function that runs at the end of this test class.
        /// </summary>
        [OneTimeTearDown]
        public void Cleanup()
        {
            File.Delete(Path.Combine(Path.GetTempPath(), TestConstants.TestExeInstaller));
            File.Delete(Path.Combine(Path.GetTempPath(), TestConstants.TestMsiInstaller));
            File.Delete(Path.Combine(Path.GetTempPath(), TestConstants.TestMsixInstaller));
            PackageParser.SetHttpMessageHandler(null);
        }

        /// <summary>
        /// Downloads the EXE installer file from HTTPS localhost and parses the package to create a manifest object.
        /// </summary>
        [Test]
        public void ParseExeInstallerFile()
        {
            var testExeInstallerPath = TestUtils.MockDownloadFile(TestConstants.TestExeInstaller);
            Assert.That(testExeInstallerPath, Is.Not.Null.And.Not.Empty);
            Manifests manifests = new Manifests();
            var installerMetadataList = new List<InstallerMetadata>
            {
                new InstallerMetadata { InstallerUrl = TestConstants.TestExeInstaller, PackageFile = testExeInstallerPath },
            };

            Assert.DoesNotThrow(() => PackageParser.ParsePackages(installerMetadataList, manifests));
            ClassicAssert.AreEqual("WingetCreateTestExeInstaller", manifests.DefaultLocaleManifest.PackageName);
            ClassicAssert.AreEqual("Microsoft Corporation", manifests.DefaultLocaleManifest.Publisher);
            ClassicAssert.AreEqual("MicrosoftCorporation.WingetCreateTestExeInstaller", manifests.VersionManifest.PackageIdentifier);
            ClassicAssert.AreEqual("Microsoft Copyright", manifests.DefaultLocaleManifest.Copyright);
            ClassicAssert.AreEqual(InstallerType.Exe, manifests.InstallerManifest.Installers.First().InstallerType);
        }

        /// <summary>
        /// Verifies that a server-supplied Content-Disposition filename containing directory
        /// traversal sequences cannot cause the installer to be written outside the intended download
        /// directory.
        /// </summary>
        [Test]
        public void DownloadFileDispositionStaysInDownloadDirectory()
        {
            string downloadedPath = null;
            try
            {
                string url = $"https://fakedomain.com/{TestConstants.TestExeInstaller}";
                string invalidFileName = @"..\..\..\..\example.exe";
                TestUtils.SetMockHttpResponseContent(TestConstants.TestExeInstaller, invalidFileName);

                downloadedPath = PackageParser.DownloadFileAsync(url, false).Result;

                string downloadRoot = Path.GetFullPath(PackageParser.InstallerDownloadPath).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                string fullDownloadedPath = Path.GetFullPath(downloadedPath);
                Assert.That(fullDownloadedPath, Does.StartWith(downloadRoot + Path.DirectorySeparatorChar), "Downloaded file escaped the installer download directory.");
                ClassicAssert.AreEqual("example.exe", Path.GetFileName(downloadedPath));
            }
            finally
            {
                if (downloadedPath != null && File.Exists(downloadedPath))
                {
                    File.Delete(downloadedPath);
                }
            }
        }

        /// <summary>
        /// Verifies that a download without a Content-Length header is rejected once it exceeds the size limit,
        /// and that the partial file is not left in the download directory.
        /// </summary>
        [Test]
        public void DownloadFileWithoutContentLengthOverLimitIsRejectedAndDeleted()
        {
            const string fileName = "size-limit-over.bin";
            string expectedPath = Path.Combine(PackageParser.InstallerDownloadPath, fileName);
            if (File.Exists(expectedPath))
            {
                File.Delete(expectedPath);
            }

            byte[] payload = new byte[2000];
            SetMockResponseWithoutContentLength(fileName, payload);

            Assert.ThrowsAsync<DownloadSizeExceededException>(
                () => PackageParser.DownloadFileAsync($"https://fakedomain.com/{fileName}", false, 1000));

            ClassicAssert.IsFalse(File.Exists(expectedPath), "Partial download was left on disk after the size limit was exceeded.");
        }

        /// <summary>
        /// Verifies that a download without a Content-Length header succeeds when it is within the size limit.
        /// </summary>
        [Test]
        public void DownloadFileWithoutContentLengthWithinLimitSucceeds()
        {
            const string fileName = "size-limit-within.bin";
            byte[] payload = new byte[2000];
            SetMockResponseWithoutContentLength(fileName, payload);

            string downloadedPath = PackageParser.DownloadFileAsync($"https://fakedomain.com/{fileName}", false, 2000).Result;
            try
            {
                ClassicAssert.AreEqual(payload.Length, new FileInfo(downloadedPath).Length);
            }
            finally
            {
                if (File.Exists(downloadedPath))
                {
                    File.Delete(downloadedPath);
                }
            }
        }

        /// <summary>
        /// Downloads the MSI installer file from HTTPS localhost and parses the package to create a manifest object.
        /// </summary>
        [Test]
        public void ParseMsiInstallerFile()
        {
            var testMsiInstallerPath = TestUtils.MockDownloadFile(TestConstants.TestMsiInstaller);
            Assert.That(testMsiInstallerPath, Is.Not.Null.And.Not.Empty);
            Manifests manifests = new Manifests();
            var installerMetadataList = new List<InstallerMetadata>
            {
                new InstallerMetadata { InstallerUrl = TestConstants.TestExeInstaller, PackageFile = testMsiInstallerPath },
            };

            Assert.DoesNotThrow(() => PackageParser.ParsePackages(installerMetadataList, manifests));
            ClassicAssert.AreEqual("WingetCreateTestMsiInstaller", manifests.DefaultLocaleManifest.PackageName);
            ClassicAssert.AreEqual("Microsoft Corporation", manifests.DefaultLocaleManifest.Publisher);
            ClassicAssert.AreEqual("MicrosoftCorporation.WingetCreateTestMsiInstaller", manifests.VersionManifest.PackageIdentifier);
            ClassicAssert.AreEqual(InstallerType.Msi, manifests.InstallerManifest.Installers.First().InstallerType);
            ClassicAssert.AreEqual("{E2650EFC-DCD3-4FAA-BBAC-FD1812B03A61}", manifests.InstallerManifest.Installers.First().ProductCode);
        }

        /// <summary>
        /// Downloads the MSIX installer file from HTTPS localhost and parses the package to create a manifest object.
        /// </summary>
        [Test]
        public void ParseMsixInstallerFile()
        {
            var testMsixInstallerPath = TestUtils.MockDownloadFile(TestConstants.TestMsixInstaller);
            Assert.That(testMsixInstallerPath, Is.Not.Null.And.Not.Empty);
            Manifests manifests = new Manifests();
            var installerMetadataList = new List<InstallerMetadata>
            {
                new InstallerMetadata { InstallerUrl = TestConstants.TestMsixInstaller, PackageFile = testMsixInstallerPath },
            };

            Assert.DoesNotThrow(() => PackageParser.ParsePackages(installerMetadataList, manifests));
            ClassicAssert.AreEqual("WingetCreateTestMsixInstaller", manifests.DefaultLocaleManifest.PackageName);
            ClassicAssert.AreEqual("Microsoft Corporation", manifests.DefaultLocaleManifest.Publisher);
            ClassicAssert.AreEqual("MicrosoftCorporation.WingetCreateTestMsixInstaller", manifests.VersionManifest.PackageIdentifier);
            ClassicAssert.AreEqual(InstallerType.Msix, manifests.InstallerManifest.Installers.First().InstallerType);
            ClassicAssert.AreEqual(2, manifests.InstallerManifest.Installers.Count);
        }

        /// <summary>
        /// Validates that multiple installer URLs works.
        /// </summary>
        [Test]
        public void ParseMultipleInstallers()
        {
            var testMsiInstallerPath = TestUtils.MockDownloadFile(TestConstants.TestMsiInstaller);
            Assert.That(testMsiInstallerPath, Is.Not.Null.And.Not.Empty);
            var testExeInstallerPath = TestUtils.MockDownloadFile(TestConstants.TestExeInstaller);
            Assert.That(testExeInstallerPath, Is.Not.Null.And.Not.Empty);
            var testMsixInstallerPath = TestUtils.MockDownloadFile(TestConstants.TestMsixInstaller);
            Assert.That(testMsixInstallerPath, Is.Not.Null.And.Not.Empty);
            Manifests manifests = new Manifests();

            var installerMetadataList = new List<InstallerMetadata>
            {
                new InstallerMetadata { InstallerUrl = TestConstants.TestExeInstaller, PackageFile = testExeInstallerPath },
                new InstallerMetadata { InstallerUrl = TestConstants.TestMsiInstaller, PackageFile = testMsiInstallerPath },
                new InstallerMetadata { InstallerUrl = TestConstants.TestMsixInstaller, PackageFile = testMsixInstallerPath },
            };

            Assert.DoesNotThrow(() => PackageParser.ParsePackages(installerMetadataList, manifests));

            // Shared properties will be parsed from all installers, with priority given to the first-parsed value.
            ClassicAssert.AreEqual("WingetCreateTestExeInstaller", manifests.DefaultLocaleManifest.PackageName);
            ClassicAssert.AreEqual("Microsoft Corporation", manifests.DefaultLocaleManifest.Publisher);
            ClassicAssert.AreEqual("1.2.3.4", manifests.VersionManifest.PackageVersion);
            ClassicAssert.AreEqual("MicrosoftCorporation.WingetCreateTestExeInstaller", manifests.VersionManifest.PackageIdentifier);

            ClassicAssert.AreEqual(4, manifests.InstallerManifest.Installers.Count);
            ClassicAssert.AreEqual(InstallerType.Exe, manifests.InstallerManifest.Installers.First().InstallerType);
            ClassicAssert.AreEqual(InstallerType.Msi, manifests.InstallerManifest.Installers.Skip(1).First().InstallerType);
            ClassicAssert.AreEqual(InstallerType.Msix, manifests.InstallerManifest.Installers.Skip(2).First().InstallerType);
            ClassicAssert.AreEqual(InstallerType.Msix, manifests.InstallerManifest.Installers.Skip(3).First().InstallerType);
        }

        /// <summary>
        /// Validates that the ParsePackageAndUpdateInstallerNode function works as expected.
        /// </summary>
        [Test]
        public void ParseAndUpdateInstaller()
        {
            var testMsiInstallerPath = TestUtils.MockDownloadFile(TestConstants.TestMsiInstaller);
            Assert.That(testMsiInstallerPath, Is.Not.Null.And.Not.Empty);

            List<string> initialManifestContent = TestUtils.GetInitialManifestContent($"TestPublisher.SingleMsixInExistingBundle.yaml");
            Manifests initialManifests = Serialization.DeserializeManifestContents(initialManifestContent);
            WingetCreateCore.Models.Singleton.Installer initialInstaller = initialManifests.SingletonManifest.Installers.First();
            Installer installer = ConvertSingletonInstaller(initialInstaller);

            bool result = PackageParser.ParsePackageAndUpdateInstallerNode(installer, testMsiInstallerPath, installer.InstallerUrl);
            ClassicAssert.IsTrue(result, "ParsePackageAndUpdateInstallerNode should return true.");
            ClassicAssert.AreEqual(InstallerType.Msi, installer.InstallerType, "InstallerType should be updated.");
            ClassicAssert.AreEqual(initialInstaller.Architecture.ToEnumAttributeValue(), installer.Architecture.ToEnumAttributeValue(), "Architecture should not change.");
            ClassicAssert.AreNotEqual(initialInstaller.InstallerSha256, installer.InstallerSha256, "InstallerSha256 should be updated.");
            ClassicAssert.AreEqual("{E2650EFC-DCD3-4FAA-BBAC-FD1812B03A61}", installer.ProductCode, "ProductCode should be updated");
        }

        /// <summary>
        /// Validates that the ParsePackageAndUpdateInstallerNode function works as expected for a zip installer.
        /// </summary>
        [Test]
        public void ParseAndUpdateZipInstaller()
        {
            var testZipInstaller = TestUtils.MockDownloadFile(TestConstants.TestZipInstaller);
            Assert.That(testZipInstaller, Is.Not.Null.And.Not.Empty);
            string extractDirectory = Path.Combine(PackageParser.InstallerDownloadPath, Path.GetFileNameWithoutExtension(testZipInstaller));

            try
            {
                ZipFile.ExtractToDirectory(testZipInstaller, extractDirectory, true);
            }
            catch (Exception e)
            {
                ClassicAssert.Fail($"Failed to extract the zip file: {e.Message}");
            }

            List<string> initialManifestContent = TestUtils.GetInitialManifestContent($"TestPublisher.ZipWithExe.yaml");
            Manifests initialManifests = Serialization.DeserializeManifestContents(initialManifestContent);
            WingetCreateCore.Models.Singleton.Installer initialInstaller = initialManifests.SingletonManifest.Installers.First();
            Installer installer = ConvertSingletonInstaller(initialInstaller);
            string nestedInstallerPath = Path.Combine(extractDirectory, installer.NestedInstallerFiles.First().RelativeFilePath);

            bool result = PackageParser.ParsePackageAndUpdateInstallerNode(installer, nestedInstallerPath, installer.InstallerUrl, testZipInstaller);
            ClassicAssert.IsTrue(result, "ParsePackageAndUpdateInstallerNode should return true.");
            ClassicAssert.AreEqual(InstallerType.Zip, installer.InstallerType, "InstallerType should not change");
            ClassicAssert.AreEqual(initialInstaller.Architecture.ToEnumAttributeValue(), installer.Architecture.ToEnumAttributeValue(), "Architecture should not change.");
            ClassicAssert.AreNotEqual(initialInstaller.InstallerSha256, installer.InstallerSha256, "InstallerSha256 should be updated");
            ClassicAssert.AreEqual(installer.InstallerSha256, PackageParser.GetFileHash(testZipInstaller), "InstallSha256 should match the hash of the zip file");
        }

        /// <summary>
        /// Converts the SingletonManifest Installer object model to the InstallerManifest Installer object model.
        /// </summary>
        /// <param name="installer">Singleton Manifest Installer object model.</param>
        /// <returns>Installer Manifest Installer object model.</returns>
        private static Installer ConvertSingletonInstaller(WingetCreateCore.Models.Singleton.Installer installer)
        {
            var config = new MapperConfiguration(
                cfg =>
                {
                    cfg.AllowNullCollections = true;
                    cfg.CreateMap<WingetCreateCore.Models.Singleton.Dependencies, WingetCreateCore.Models.Installer.Dependencies>();
                    cfg.CreateMap<WingetCreateCore.Models.Singleton.NestedInstallerFile, WingetCreateCore.Models.Installer.NestedInstallerFile>();
                    cfg.CreateMap<WingetCreateCore.Models.Singleton.Installer, WingetCreateCore.Models.Installer.Installer>();
                    cfg.CreateMap<WingetCreateCore.Models.Singleton.InstallerSwitches, WingetCreateCore.Models.Installer.InstallerSwitches>();
                },
                NullLoggerFactory.Instance);
            var mapper = config.CreateMapper();

            return mapper.Map<Installer>(installer);
        }

        /// <summary>
        /// Sets up a mocked HTTP response for the given file name whose body is streamed without a Content-Length header.
        /// </summary>
        /// <param name="fileName">File name in the mocked URL.</param>
        /// <param name="payload">Body of the mocked response.</param>
        private static void SetMockResponseWithoutContentLength(string fileName, byte[] payload)
        {
            var handlerMock = new Mock<HttpMessageHandler>();
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new UnknownLengthContent(payload),
            };

            handlerMock
                .Protected()
                .Setup<Task<HttpResponseMessage>>(
                    "SendAsync",
                    ItExpr.Is<HttpRequestMessage>(x => x.RequestUri.AbsoluteUri == $"https://fakedomain.com/{fileName}"),
                    ItExpr.IsAny<CancellationToken>())
                .ReturnsAsync(response);

            PackageParser.SetHttpMessageHandler(handlerMock.Object);
        }

        /// <summary>
        /// HTTP content whose length cannot be computed up front, so no Content-Length header is reported.
        /// This mirrors a chunked response, where the size is only known once the body has been read.
        /// </summary>
        private sealed class UnknownLengthContent : HttpContent
        {
            private readonly byte[] payload;

            public UnknownLengthContent(byte[] payload)
            {
                this.payload = payload;
            }

            protected override Task SerializeToStreamAsync(Stream stream, TransportContext context)
            {
                return stream.WriteAsync(this.payload, 0, this.payload.Length);
            }

            protected override bool TryComputeLength(out long length)
            {
                length = 0;
                return false;
            }
        }
    }
}
