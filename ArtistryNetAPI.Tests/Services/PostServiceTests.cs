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
    public async Task CreatePostAsync_WhenNoImages_PersistsPostWithoutImageUrl()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var sut = CreateSut(context);
        var post = new Post { Description = "a post with no images" };

        // Act
        await sut.CreatePostAsync(post, images: null, userId: "owner-id");

        // Assert
        var saved = await context.Posts.Include(p => p.Images).SingleAsync();
        saved.UserId.Should().Be("owner-id");
        saved.ImageUrl.Should().BeNull();
        saved.Images.Should().BeEmpty();
    }

    [Fact]
    public async Task CreatePostAsync_WhenMultipleImages_SavesInOrderAndFirstBecomesImageUrl()
    {
        // Arrange
        using var context = CreateInMemoryContext();

        var image0 = Mock.Of<IFormFile>();
        var image1 = Mock.Of<IFormFile>();
        var image2 = Mock.Of<IFormFile>();

        var fileStorageMock = new Mock<IFileStorage>();
        fileStorageMock.Setup(s => s.SaveAsync(image0, "images/posts")).ReturnsAsync("stored-0.jpg");
        fileStorageMock.Setup(s => s.SaveAsync(image1, "images/posts")).ReturnsAsync("stored-1.jpg");
        fileStorageMock.Setup(s => s.SaveAsync(image2, "images/posts")).ReturnsAsync("stored-2.jpg");

        var sut = CreateSut(context, fileStorageMock.Object);
        var post = new Post { Description = "a post with three images" };

        // Act
        await sut.CreatePostAsync(post, new[] { image0, image1, image2 }, userId: "owner-id");

        // Assert
        var saved = await context.Posts.Include(p => p.Images).SingleAsync();
        saved.ImageUrl.Should().Be("stored-0.jpg");
        saved.Images.OrderBy(i => i.SortOrder).Select(i => i.FileName)
            .Should().ContainInOrder("stored-0.jpg", "stored-1.jpg", "stored-2.jpg");
        saved.Images.OrderBy(i => i.SortOrder).Select(i => i.SortOrder)
            .Should().ContainInOrder(0, 1, 2);

        fileStorageMock.Verify(s => s.SaveAsync(It.IsAny<IFormFile>(), "images/posts"), Times.Exactly(3));
    }

    [Fact]
    public async Task GetPostCountsAsync_WhenPostHasActivity_ReturnsCorrectTotals()
    {
        // Arrange — one post with mixed likes, shares, saves
        using var context = CreateInMemoryContext();
        context.Posts.Add(new Post { Id = 1, UserId = "owner", Description = "p1" });
        context.Likes.AddRange(
            new Like { PostId = 1, UserId = "user-a" },
            new Like { PostId = 1, UserId = "user-b" },
            new Like { PostId = 1, UserId = "user-c" });
        context.Shares.Add(new Share { PostId = 1, UserId = "user-a" });
        context.Saves.AddRange(
            new Save { PostId = 1, UserId = "user-a" },
            new Save { PostId = 1, UserId = "user-b" });
        await context.SaveChangesAsync();

        var sut = CreateSut(context);

        // Act
        var result = await sut.GetPostCountsAsync(1);

        // Assert
        result.Should().NotBeNull();
        result!.Likes.Should().Be(3);
        result.Shares.Should().Be(1);
        result.Saves.Should().Be(2);
    }

    [Fact]
    public async Task GetPostCountsAsync_WhenPostHasNoActivity_ReturnsZeros()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        context.Posts.Add(new Post { Id = 1, UserId = "owner" });
        await context.SaveChangesAsync();

        var sut = CreateSut(context);

        // Act
        var result = await sut.GetPostCountsAsync(1);

        // Assert
        result.Should().NotBeNull();
        result!.Likes.Should().Be(0);
        result.Shares.Should().Be(0);
        result.Saves.Should().Be(0);
    }

    [Fact]
    public async Task GetPostCountsAsync_WhenUserDoubleClicks_CountsThatUserOnce()
    {
        // Arrange — same user appears multiple times per table (no unique constraint)
        using var context = CreateInMemoryContext();
        context.Posts.Add(new Post { Id = 1, UserId = "owner" });
        context.Likes.AddRange(
            new Like { PostId = 1, UserId = "user-a" },
            new Like { PostId = 1, UserId = "user-a" },
            new Like { PostId = 1, UserId = "user-b" });
        context.Shares.AddRange(
            new Share { PostId = 1, UserId = "user-a" },
            new Share { PostId = 1, UserId = "user-a" });
        context.Saves.AddRange(
            new Save { PostId = 1, UserId = "user-a" },
            new Save { PostId = 1, UserId = "user-a" },
            new Save { PostId = 1, UserId = "user-a" });
        await context.SaveChangesAsync();

        var sut = CreateSut(context);

        // Act
        var result = await sut.GetPostCountsAsync(1);

        // Assert
        result.Should().NotBeNull();
        result!.Likes.Should().Be(2);
        result.Shares.Should().Be(1);
        result.Saves.Should().Be(1);
    }

    [Fact]
    public async Task GetPostCountsAsync_IgnoresActivityOnOtherPosts()
    {
        // Arrange — activity on post 2 must not count toward post 1
        using var context = CreateInMemoryContext();
        context.Posts.AddRange(
            new Post { Id = 1, UserId = "owner" },
            new Post { Id = 2, UserId = "owner" });
        context.Likes.AddRange(
            new Like { PostId = 1, UserId = "user-a" },
            new Like { PostId = 2, UserId = "user-b" },
            new Like { PostId = 2, UserId = "user-c" });
        context.Shares.Add(new Share { PostId = 2, UserId = "user-b" });
        context.Saves.Add(new Save { PostId = 2, UserId = "user-b" });
        await context.SaveChangesAsync();

        var sut = CreateSut(context);

        // Act
        var result = await sut.GetPostCountsAsync(1);

        // Assert
        result.Should().NotBeNull();
        result!.Likes.Should().Be(1);
        result.Shares.Should().Be(0);
        result.Saves.Should().Be(0);
    }

    [Fact]
    public async Task GetPostCountsAsync_WhenPostDoesNotExist_ReturnsNull()
    {
        // Arrange
        using var context = CreateInMemoryContext();
        var sut = CreateSut(context);

        // Act
        var result = await sut.GetPostCountsAsync(999);

        // Assert
        result.Should().BeNull();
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
