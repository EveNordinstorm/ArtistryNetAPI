using ArtistryNetAPI.Data;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Interfaces;
using ArtistryNetAPI.Services;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Moq;

namespace ArtistryNetAPI.Tests.Services;

public class PostServiceTests
{
    private static ApplicationDbContext CreateInMemoryContext()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase(databaseName: Guid.NewGuid().ToString())
            .Options;

        return new ApplicationDbContext(options);
    }

    private static PostService CreateSut(ApplicationDbContext context, IFileStorage? fileStorage = null)
    {
        return new PostService(context, fileStorage ?? Mock.Of<IFileStorage>());
    }

    [Fact]
    public async Task CreatePostAsync_WhenImageIsNull_PersistsPostWithoutImageUrl()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var sut = CreateSut(context);
        var post = new Post { Description = "a post with no image" };

        // Act
        await sut.CreatePostAsync(post, image: null!, userId: "owner-id");

        // Assert
        var saved = await context.Posts.SingleAsync();
        saved.UserId.Should().Be("owner-id");
        saved.Description.Should().Be("a post with no image");
        saved.ImageUrl.Should().BeNull();
    }

    [Fact]
    public async Task CreatePostAsync_WhenImageProvided_DelegatesToFileStorageAndSetsImageUrl()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var image = Mock.Of<IFormFile>();

        var fileStorageMock = new Mock<IFileStorage>();
        fileStorageMock
            .Setup(s => s.SaveAsync(image, "images/posts"))
            .ReturnsAsync("stored-name_portrait.jpg");

        var sut = CreateSut(context, fileStorageMock.Object);
        var post = new Post { Description = "a post with image" };

        // Act
        await sut.CreatePostAsync(post, image, userId: "owner-id");

        // Assert
        var saved = await context.Posts.SingleAsync();
        saved.UserId.Should().Be("owner-id");
        saved.ImageUrl.Should().Be("stored-name_portrait.jpg");

        fileStorageMock.Verify(s => s.SaveAsync(image, "images/posts"), Times.Once);
    }

    [Fact]
    public async Task DeletePostAsync_WhenPostDoesNotExist_ReturnsNull()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var sut = CreateSut(context);

        // Act
        var result = await sut.DeletePostAsync(postId: 999, userId: "any-user");

        // Assert
        result.Should().BeNull();
    }

    [Fact]
    public async Task DeletePostAsync_WhenUserIsNotOwner_ReturnsFalse()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        context.Posts.Add(new Post { Id = 1, UserId = "owner-id", Description = "hello" });
        await context.SaveChangesAsync();

        var sut = CreateSut(context);

        // Act
        var result = await sut.DeletePostAsync(postId: 1, userId: "someone-else");

        // Assert
        result.Should().BeFalse();
        context.Posts.Should().ContainSingle(p => p.Id == 1);
    }

    [Fact]
    public async Task DeletePostAsync_WhenUserIsOwner_ReturnsTrueAndRemovesPost()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        context.Posts.Add(new Post { Id = 1, UserId = "owner-id", Description = "hello" });
        await context.SaveChangesAsync();

        var sut = CreateSut(context);

        // Act
        var result = await sut.DeletePostAsync(postId: 1, userId: "owner-id");

        // Assert
        result.Should().BeTrue();
        context.Posts.Should().BeEmpty();
    }
}
