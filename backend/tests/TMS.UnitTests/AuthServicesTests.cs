using TMS.Application.DTOs.AuthDTOs;
using TMS.Application.DTOs.EmailVerificationDTOs;
using TMS.Application.Interfaces;
using TMS.Application.Interfaces.Communication;
using TMS.Application.Interfaces.Repositories;
using TMS.Application.Interfaces.Security;
using TMS.Application.Services;
using TMS.Domain.Entities;
using TMS.Domain.Enums;

namespace TMS.UnitTests;

public class AuthServicesTests
{
    private readonly IUserRepository _users = Substitute.For<IUserRepository>();
    private readonly IJwtTokenGenerator _jwt = Substitute.For<IJwtTokenGenerator>();
    private readonly IPasswordHasher _hasher = Substitute.For<IPasswordHasher>();
    private readonly IEmailQueue _email = Substitute.For<IEmailQueue>();
    private readonly IAuditLogRepository _audit = Substitute.For<IAuditLogRepository>();
    private readonly AuthServices _service;

    public AuthServicesTests()
    {
        _jwt.GenerateToken(Arg.Any<User>()).Returns("token");
        _hasher.Hash(Arg.Any<string>()).Returns("hash");
        _users.TryUseVerificationAttemptAsync(Arg.Any<int>(), Arg.Any<int>()).Returns(true);
        _service = new AuthServices(_users, _jwt, _hasher, _email, _audit, Substitute.For<ICurrentUserService>());
    }

    [Fact]
    public async Task Login_WithCorrectPassword_ReturnsTokenAndLogsLogin()
    {
        GivenUser(new User { Id = 7, Username = "ana", IsEmailVerified = true, Role = Roles.QualitySupervisor });

        var result = await _service.LoginAsync(new LogInDTO { Username = "ana", Password = "correct" });

        Assert.Equal("token", result.Token);
        Assert.Equal("QualitySupervisor", result.Role);
        await _audit.Received(1).AddAsync(Arg.Is<AuditLog>(log => log.Action == AuditAction.Login && log.UserId == 7));
    }

    [Fact]
    public async Task Login_WithWrongPassword_IsRejectedAndLogged()
    {
        GivenUser(new User { Id = 7, Username = "ana", IsEmailVerified = true });

        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _service.LoginAsync(new LogInDTO { Username = "ana", Password = "wrong" }));

        await _audit.Received(1).AddAsync(Arg.Is<AuditLog>(log => log.Action == AuditAction.LoginFailed));
    }

    [Fact]
    public async Task Login_WithUnknownUsername_StillDoesPasswordWork()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _service.LoginAsync(new LogInDTO { Username = "nobody", Password = "secret" }));

        _hasher.Received(1).VerifyDummy("secret");
    }

    [Fact]
    public async Task Login_WithDeactivatedAccount_GivesSameMessageAsWrongPassword()
    {
        GivenUser(new User { Username = "ana", IsEmailVerified = true, IsActive = false });

        var deactivated = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _service.LoginAsync(new LogInDTO { Username = "ana", Password = "correct" }));
        var wrongPassword = await Assert.ThrowsAsync<UnauthorizedAccessException>(
            () => _service.LoginAsync(new LogInDTO { Username = "ana", Password = "wrong" }));

        Assert.Equal(wrongPassword.Message, deactivated.Message);
    }

    [Fact]
    public async Task Register_WithExistingEmail_GivesSameMessageButSendsNothing()
    {
        var fresh = await _service.RegisterAsync(Registration("new@test.local"));
        _email.ClearReceivedCalls();
        _users.FindByEmailAsync("taken@test.local").Returns(new User());

        var existing = await _service.RegisterAsync(Registration("taken@test.local"));

        Assert.Equal(fresh.Message, existing.Message);
        _email.DidNotReceiveWithAnyArgs().Enqueue(default!);
    }

    [Fact]
    public async Task Register_WithExistingEmail_StillHashesThePassword()
    {
        _users.FindByEmailAsync("taken@test.local").Returns(new User());

        await _service.RegisterAsync(Registration("taken@test.local"));

        _hasher.Received(1).Hash("Password1!");
    }

    [Fact]
    public async Task Register_EscapesHtmlInNameBeforeSendingEmail()
    {
        var dto = Registration("new@test.local");
        dto.Name = "<a href='https://evil.test'>Click</a>";

        await _service.RegisterAsync(dto);

        _email.Received(1).Enqueue(Arg.Is<EmailMessage>(message =>
            message.To == "new@test.local" && !message.HtmlBody.Contains("<a href") && message.HtmlBody.Contains("&lt;a href")));
    }

    [Fact]
    public async Task VerifyEmail_WithExpiredCode_DoesNotCreateUser()
    {
        GivenPending(expiry: DateTime.UtcNow.AddMinutes(-1));

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.VerifyEmailAsync(Verify("123456")));

        await _users.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task VerifyEmail_WhenAttemptsAreUsedUp_RejectsEvenTheCorrectCode()
    {
        GivenPending();
        _users.TryUseVerificationAttemptAsync(Arg.Any<int>(), Arg.Any<int>()).Returns(false);

        await Assert.ThrowsAsync<InvalidOperationException>(() => _service.VerifyEmailAsync(Verify("123456")));

        await _users.DidNotReceiveWithAnyArgs().Add(default!);
    }

    [Fact]
    public async Task ResendCode_WhenAttemptsAreUsedUp_KeepsOldCodeAndSendsNothing()
    {
        var pending = GivenPending();
        pending.FailedVerificationAttempts = 5;

        await _service.ResendVerificationCodeAsync(new ResendVerificationCodeDTO { Email = pending.Email });

        Assert.Equal("123456", pending.VerificationCode);
        _email.DidNotReceiveWithAnyArgs().Enqueue(default!);
    }

    private void GivenUser(User user)
    {
        user.PasswordHash = "hash";
        _users.FindByUsernameAsync(user.Username).Returns(user);
        _hasher.Verify("correct", "hash").Returns(true);
    }

    private PendingUserRegistration GivenPending(DateTime? expiry = null)
    {
        var pending = new PendingUserRegistration
        {
            Id = 1,
            Email = "ana@test.local",
            VerificationCode = "123456",
            VerificationCodeExpiry = expiry ?? DateTime.UtcNow.AddMinutes(5)
        };
        _users.FindPendingByEmailAsync(pending.Email).Returns(pending);
        return pending;
    }

    private static VerifyEmailDto Verify(string code) => new() { Email = "ana@test.local", Code = code };

    private static RegistrationDTO Registration(string email) => new()
    {
        Name = "Ana", Surname = "Test", Username = "ana", Email = email, Password = "Password1!"
    };
}
