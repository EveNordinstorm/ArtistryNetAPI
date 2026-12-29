using ArtistryNetAPI.Utilities;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Moq;

namespace ArtistryNetAPI.Tests.Utilities;

public class ImageUploadValidationTests
{
    private static IFormFile FakeFile(string fileName, string contentType, long length = 1024)
    {
        var mock = new Mock<IFormFile>();
        mock.Setup(f => f.FileName).Returns(fileName);
        mock.Setup(f => f.ContentType).Returns(contentType);
        mock.Setup(f => f.Length).Returns(length);
        return mock.Object;
    }

    [Fact]
    public void Validate_ValidImages_ReturnsNull()
    {
        var files = new[] { FakeFile("a.jpg", "image/jpeg"), FakeFile("b.png", "image/png") };

        var result = ImageUploadValidation.Validate(files, requireAtLeastOne: false);

        result.Should().BeNull();
    }

    [Fact]
    public void Validate_NoFilesWhenRequired_ReturnsError()
    {
        var result = ImageUploadValidation.Validate(new List<IFormFile>(), requireAtLeastOne: true);

        result.Should().Be("At least one image is required.");
    }

    [Fact]
    public void Validate_NoFilesWhenNotRequired_ReturnsNull()
    {
        var result = ImageUploadValidation.Validate(new List<IFormFile>(), requireAtLeastOne: false);

        result.Should().BeNull();
    }

    [Fact]
    public void Validate_MoreThanFiveFiles_ReturnsError()
    {
        var files = Enumerable.Range(0, 6).Select(i => FakeFile($"f{i}.jpg", "image/jpeg")).ToList();

        var result = ImageUploadValidation.Validate(files, requireAtLeastOne: false);

        result.Should().Be("A maximum of 5 images is allowed.");
    }

    [Fact]
    public void Validate_FileOverTenMegabytes_ReturnsError()
    {
        var files = new[] { FakeFile("huge.jpg", "image/jpeg", length: 10L * 1024 * 1024 + 1) };

        var result = ImageUploadValidation.Validate(files, requireAtLeastOne: false);

        result.Should().Be("Each image must be 10MB or smaller.");
    }

    [Fact]
    public void Validate_DisallowedExtension_ReturnsError()
    {
        var files = new[] { FakeFile("payload.exe", "application/octet-stream") };

        var result = ImageUploadValidation.Validate(files, requireAtLeastOne: false);

        result.Should().Be("Only .jpg, .jpeg, .png, .webp or .gif images are allowed.");
    }

    [Fact]
    public void Validate_ExtensionAndContentTypeMismatch_ReturnsError()
    {
        // Looks like a jpg but claims to be png — reject
        var files = new[] { FakeFile("stealth.jpg", "image/png") };

        var result = ImageUploadValidation.Validate(files, requireAtLeastOne: false);

        result.Should().Be("Only .jpg, .jpeg, .png, .webp or .gif images are allowed.");
    }
}
