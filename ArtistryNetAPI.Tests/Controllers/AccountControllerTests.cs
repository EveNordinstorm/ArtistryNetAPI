using ArtistryNetAPI.Data;
using ArtistryNetAPI.Entities;
using ArtistryNetAPI.Interfaces;
using ArtistryNetAPI.Models;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace ArtistryNetAPI.Tests.Controllers;

public class AccountControllerTests
{
    private readonly Mock<IUserService> _userService = new();
    private readonly Mock<ITokenService> _tokenService = new();
    private readonly ILogger<AccountController> _logger = NullLogger<AccountController>.Instance;

    private AccountController CreateSut()
    {
        var options = new DbContextOptionsBuilder<ApplicationDbContext>()
            .UseInMemoryDatabase($"AccountControllerTests_{Guid.NewGuid()}")
            .Options;
        var dbContext = new ApplicationDbContext(options);

        var controller = new AccountController(_userService.Object, _tokenService.Object, dbContext, _logger);

        var urlHelper = new Mock<IUrlHelper>();
        urlHelper.Setup(u => u.Content(It.IsAny<string>()))
                 .Returns<string>(path => path);
        controller.Url = urlHelper.Object;

        return controller;
    }

    [Fact]
    public async Task Login_WithValidCredentials_ReturnsOkWithToken()
    {
        // Arrange
        var user = new ApplicationUser { UserName = "alice", Email = "alice@example.com" };
        _userService.Setup(s => s.FindByUserNameAsync("alice")).ReturnsAsync(user);
        _userService.Setup(s => s.CheckPasswordAsync(user, "correct-password")).ReturnsAsync(true);
        _tokenService.Setup(t => t.GenerateToken(user)).Returns("fake-jwt");

        var sut = CreateSut();

        // Act
        var result = await sut.Login(new LoginModel { UserName = "alice", Password = "correct-password" });

        // Assert
        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new
        {
            Token = "fake-jwt",
            UserName = "alice",
            Email = "alice@example.com"
        }, options => options.ExcludingMissingMembers());

        _tokenService.Verify(t => t.GenerateToken(user), Times.Once);
    }

    [Fact]
    public async Task Login_WithWrongPassword_ReturnsUnauthorizedAndDoesNotIssueToken()
    {
        // Arrange
        var user = new ApplicationUser { UserName = "alice" };
        _userService.Setup(s => s.FindByUserNameAsync("alice")).ReturnsAsync(user);
        _userService.Setup(s => s.CheckPasswordAsync(user, "wrong")).ReturnsAsync(false);

        var sut = CreateSut();

        // Act
        var result = await sut.Login(new LoginModel { UserName = "alice", Password = "wrong" });

        // Assert
        result.Should().BeOfType<UnauthorizedObjectResult>();
        _tokenService.Verify(t => t.GenerateToken(It.IsAny<ApplicationUser>()), Times.Never);
    }

    [Fact]
    public async Task Login_WhenUserDoesNotExist_ReturnsUnauthorized()
    {
        // Arrange
        _userService.Setup(s => s.FindByUserNameAsync("ghost")).ReturnsAsync((ApplicationUser?)null);

        var sut = CreateSut();

        // Act
        var result = await sut.Login(new LoginModel { UserName = "ghost", Password = "anything" });

        // Assert
        result.Should().BeOfType<UnauthorizedObjectResult>();
        _userService.Verify(s => s.CheckPasswordAsync(It.IsAny<ApplicationUser>(), It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Register_WhenRegistrationSucceeds_ReturnsOkWithToken()
    {
        // Arrange
        var model = new RegisterModel { UserName = "newbie", Email = "n@x.com", Password = "P@ss" };
        var createdUser = new ApplicationUser { UserName = "newbie" };

        _userService
            .Setup(s => s.RegisterUserAsync(model))
            .ReturnsAsync(new ObjectResult("User registered successfully.") { StatusCode = StatusCodes.Status200OK });
        _userService.Setup(s => s.FindByUserNameAsync("newbie")).ReturnsAsync(createdUser);
        _tokenService.Setup(t => t.GenerateToken(createdUser)).Returns("new-user-token");

        var sut = CreateSut();

        // Act
        var result = await sut.Register(model);

        // Assert
        var ok = result.Should().BeOfType<OkObjectResult>().Subject;
        ok.Value.Should().BeEquivalentTo(new { Token = "new-user-token" }, o => o.ExcludingMissingMembers());
    }

    [Fact]
    public async Task Register_WhenUserNameAlreadyExists_ReturnsBadRequestAndDoesNotIssueToken()
    {
        // Arrange — service returns a 400 ObjectResult (duplicate username)
        var model = new RegisterModel { UserName = "taken", Email = "t@x.com", Password = "P@ss" };

        _userService
            .Setup(s => s.RegisterUserAsync(model))
            .ReturnsAsync(new ObjectResult("That username is already taken.") { StatusCode = StatusCodes.Status400BadRequest });

        var sut = CreateSut();

        // Act
        var result = await sut.Register(model);

        // Assert
        var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        badRequest.Value.Should().BeEquivalentTo(
            new { Message = "That username is already taken." },
            o => o.ExcludingMissingMembers());
        _tokenService.Verify(t => t.GenerateToken(It.IsAny<ApplicationUser>()), Times.Never);
        _userService.Verify(s => s.FindByUserNameAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task Register_WhenServiceSucceedsButUserLookupFails_ReturnsBadRequestWithFallbackMessage()
    {
        // Arrange — service claims success but user can't be found afterwards
        var model = new RegisterModel { UserName = "ghost", Email = "g@x.com", Password = "P@ss" };

        _userService
            .Setup(s => s.RegisterUserAsync(model))
            .ReturnsAsync(new ObjectResult("User registered successfully.") { StatusCode = StatusCodes.Status200OK });
        _userService
            .Setup(s => s.FindByUserNameAsync("ghost"))
            .ReturnsAsync((ApplicationUser?)null);

        var sut = CreateSut();

        // Act
        var result = await sut.Register(model);

        // Assert — don't leak the service's success text
        var badRequest = result.Should().BeOfType<BadRequestObjectResult>().Subject;
        badRequest.Value.Should().BeEquivalentTo(
            new { Message = "User registration failed." },
            o => o.ExcludingMissingMembers());
        _tokenService.Verify(t => t.GenerateToken(It.IsAny<ApplicationUser>()), Times.Never);
    }

    [Fact]
    public async Task GetUserById_WhenUserMissing_ReturnsNotFound()
    {
        // Arrange
        _userService.Setup(s => s.FindByIdAsync("missing-id")).ReturnsAsync((ApplicationUser?)null);

        var sut = CreateSut();

        // Act
        var result = await sut.GetUserById("missing-id");

        // Assert
        result.Should().BeOfType<NotFoundObjectResult>();
    }
}
