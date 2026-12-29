using System;
using System.Threading;
using System.Threading.Tasks;
using Awam.Core;
using Xunit;

namespace Awam.Tests;

public class V0231UpdateProbeTests
{
    const string AtomTagOnly = """
    <?xml version="1.0" encoding="UTF-8"?>
    <feed xmlns="http://www.w3.org/2005/Atom">
      <title>Release notes from awam</title>
      <entry>
        <updated>2026-12-19T15:00:00Z</updated>
        <link rel="alternate" type="text/html" href="https://github.com/mrsealhh/awam/releases/tag/v0.24.0"/>
        <title>Awam v0.24.0</title>
        <content type="html">&lt;p&gt;Notes&lt;/p&gt;</content>
      </entry>
    </feed>
    """;

    const string ApiWithAsset = """
    [
      {
        "tag_name": "v0.24.0",
        "name": "Awam v0.24.0",
        "body": "Notes",
        "html_url": "https://github.com/mrsealhh/awam/releases/tag/v0.24.0",
        "published_at": "2026-12-19T15:00:00Z",
        "prerelease": false,
        "draft": false,
        "assets": [
          { "name": "Awam.exe", "browser_download_url": "https://example.test/releases/download/v0.24.0/Awam.exe", "size": 1234 }
        ]
      }
    ]
    """;

    const string ApiWithoutAsset = """
    [
      {
        "tag_name": "v0.24.0",
        "name": "Awam v0.24.0",
        "body": "Notes",
        "html_url": "https://github.com/mrsealhh/awam/releases/tag/v0.24.0",
        "published_at": "2026-12-19T15:00:00Z",
        "prerelease": false,
        "draft": false,
        "assets": []
      }
    ]
    """;

    [Fact]
    public async Task CheckAsync_UnpublishedTag_WithMissingAsset_IsNotOffered()
    {
        string? probed = null;
        Task<string> Fetch(string url, CancellationToken ct) => Task.FromResult(AtomTagOnly);
        Task<bool> Probe(string url, CancellationToken ct) { probed = url; return Task.FromResult(false); }
        var result = await UpdateService.CheckAsync("0.20.9", allowPrerelease: false, fetchText: Fetch, probeAsset: Probe);
        Assert.True(result.Success);
        Assert.True(result.UpToDate);
        Assert.Null(result.Release);
        Assert.Null(result.Error);
        Assert.Equal("https://github.com/mrsealhh/awam/releases/download/v0.24.0/Awam-Setup.exe", probed);
    }

    [Fact]
    public async Task CheckAsync_PublishedAsset_ReturnsReleaseAfterProbe()
    {
        string? probed = null;
        Task<string> Fetch(string url, CancellationToken ct) => Task.FromResult(AtomTagOnly);
        Task<bool> Probe(string url, CancellationToken ct) { probed = url; return Task.FromResult(true); }
        var result = await UpdateService.CheckAsync("0.20.9", allowPrerelease: false, fetchText: Fetch, probeAsset: Probe);
        Assert.True(result.Success);
        Assert.False(result.UpToDate);
        Assert.NotNull(result.Release);
        Assert.Equal("v0.24.0", result.Release!.Tag);
        Assert.NotNull(probed);
    }

    [Fact]
    public async Task CheckAsync_ProbeThrows_IsTreatedAsUnavailable()
    {
        Task<string> Fetch(string url, CancellationToken ct) => Task.FromResult(ApiWithAsset);
        Task<bool> Probe(string url, CancellationToken ct) => throw new InvalidOperationException("probe failed");
        var result = await UpdateService.CheckAsync("0.20.9", allowPrerelease: false, fetchText: Fetch, probeAsset: Probe);
        Assert.True(result.Success);
        Assert.True(result.UpToDate);
        Assert.Null(result.Release);
    }

    [Fact]
    public async Task CheckAsync_ApiReleaseWithoutAsset_IsNotOffered()
    {
        int probes = 0;
        Task<string> Fetch(string url, CancellationToken ct) => Task.FromResult(ApiWithoutAsset);
        Task<bool> Probe(string url, CancellationToken ct) { probes++; return Task.FromResult(true); }
        var result = await UpdateService.CheckAsync("0.20.9", allowPrerelease: false, fetchText: Fetch, probeAsset: Probe);
        Assert.True(result.Success);
        Assert.True(result.UpToDate);
        Assert.Null(result.Release);
        Assert.Equal(0, probes);
    }

    [Fact]
    public void ProcessGroupingStrings_AreTranslatedInAllSevenLanguages()
    {
        string[] keys =
        [
            "主进程自身：{0}\n其余 {1} 个子进程合计：{2}",
            "主进程自身",
            "其余 {0} 个子进程合计",
        ];
        foreach (AppLanguage language in Enum.GetValues<AppLanguage>())
        {
            foreach (string key in keys)
            {
                string translated = Localizer.Translate(language, key);
                Assert.False(string.IsNullOrWhiteSpace(translated));
                Assert.Contains(language == AppLanguage.ZhHans ? key : translated, translated);
                if (language != AppLanguage.ZhHans) Assert.NotEqual(key, translated);
            }
        }
    }

    [Fact]
    public void Download404Message_IsTranslatedInAllSevenLanguages()
    {
        const string key = "下载地址暂不可用（HTTP 404）：版本资源可能尚未上传，请稍后重试。";
        foreach (AppLanguage language in Enum.GetValues<AppLanguage>())
        {
            string translated = Localizer.Translate(language, key);
            Assert.False(string.IsNullOrWhiteSpace(translated));
            if (language != AppLanguage.ZhHans) Assert.NotEqual(key, translated);
        }
    }
}
