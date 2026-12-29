using ArtistryNetAPI.Utilities;
using FluentAssertions;

namespace ArtistryNetAPI.Tests.Utilities;

public class ImageUrlsBuilderTests
{
    // Simulates IUrlHelper.Content: rewrites "~/..." to "/..."
    private static string PassthroughUrl(string virtualPath) => virtualPath.TrimStart('~');

    [Fact]
    public void Build_WithImages_ReturnsOrderedUrls()
    {
        var images = new[]
        {
            ("b.jpg", 1),
            ("a.jpg", 0),
            ("c.jpg", 2)
        };

        var result = ImageUrlsBuilder.Build(images, legacyImageUrl: "ignored.jpg", "images/posts", PassthroughUrl);

        result.Should().ContainInOrder("/images/posts/a.jpg", "/images/posts/b.jpg", "/images/posts/c.jpg");
    }

    [Fact]
    public void Build_WithNoImagesButLegacyUrl_ReturnsSingleEntryFromLegacy()
    {
        var result = ImageUrlsBuilder.Build(
            images: Array.Empty<(string, int)>(),
            legacyImageUrl: "old.jpg",
            "images/posts",
            PassthroughUrl);

        result.Should().ContainSingle().Which.Should().Be("/images/posts/old.jpg");
    }

    [Fact]
    public void Build_WithNullImagesButLegacyUrl_ReturnsSingleEntryFromLegacy()
    {
        var result = ImageUrlsBuilder.Build(
            images: null,
            legacyImageUrl: "old.jpg",
            "images/posts",
            PassthroughUrl);

        result.Should().ContainSingle().Which.Should().Be("/images/posts/old.jpg");
    }

    [Fact]
    public void Build_WithNoImagesAndNoLegacy_ReturnsEmptyArray()
    {
        var result = ImageUrlsBuilder.Build(
            images: Array.Empty<(string, int)>(),
            legacyImageUrl: null,
            "images/posts",
            PassthroughUrl);

        result.Should().BeEmpty();
    }

    [Fact]
    public void Build_WithNoImagesAndEmptyLegacy_ReturnsEmptyArray()
    {
        var result = ImageUrlsBuilder.Build(
            images: Array.Empty<(string, int)>(),
            legacyImageUrl: "",
            "images/posts",
            PassthroughUrl);

        result.Should().BeEmpty();
    }
}
