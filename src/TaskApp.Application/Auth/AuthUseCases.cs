using FluentValidation;
using MediatR;
using TaskApp.Application.Common;
using TaskApp.Domain.Users;

namespace TaskApp.Application.Auth;

/// <summary>
/// Содержит данные аутентифицированного пользователя и новую пару токенов.
/// </summary>
/// <param name="UserId">Идентификатор аутентифицированного пользователя.</param>
/// <param name="DisplayName">Отображаемое имя пользователя.</param>
/// <param name="AccessToken">Подписанный короткоживущий access token.</param>
/// <param name="RefreshToken">Исходный refresh token, возвращаемый только клиенту.</param>
/// <param name="RefreshTokenExpiresAt">Время истечения refresh token в UTC.</param>
public sealed record AuthResponse(
    Guid UserId,
    string DisplayName,
    string AccessToken,
    string RefreshToken,
    DateTime RefreshTokenExpiresAt);

/// <summary>Регистрирует пользователя и выдаёт начальную пару токенов.</summary>
/// <param name="Email">Email пользователя.</param>
/// <param name="DisplayName">Публичное отображаемое имя.</param>
/// <param name="Password">Исходный пароль для хеширования.</param>
public sealed record RegisterCommand(string Email, string DisplayName, string Password) : IRequest<Result<AuthResponse>>;

/// <summary>Аутентифицирует пользователя по email и паролю.</summary>
/// <param name="Email">Email пользователя.</param>
/// <param name="Password">Исходный пароль.</param>
public sealed record LoginCommand(string Email, string Password) : IRequest<Result<AuthResponse>>;

/// <summary>Ротирует действующий refresh token и выдаёт новую пару токенов.</summary>
/// <param name="RefreshToken">Исходный refresh token для ротации.</param>
public sealed record RefreshCommand(string RefreshToken) : IRequest<Result<AuthResponse>>;

/// <summary>Отзывает активный refresh token.</summary>
/// <param name="RefreshToken">Исходный refresh token для отзыва.</param>
public sealed record RevokeCommand(string RefreshToken) : IRequest<Result<bool>>;

/// <summary>Проверяет входные данные регистрации пользователя.</summary>
public sealed class RegisterValidator : AbstractValidator<RegisterCommand>
{
    /// <summary>Инициализирует правила проверки регистрации.</summary>
    public RegisterValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress().MaximumLength(320);
        RuleFor(x => x.DisplayName).NotEmpty().MaximumLength(100);
        RuleFor(x => x.Password).MinimumLength(10).MaximumLength(200);
    }
}

/// <summary>Проверяет учётные данные входа перед аутентификацией.</summary>
public sealed class LoginValidator : AbstractValidator<LoginCommand>
{
    /// <summary>Инициализирует правила проверки входа.</summary>
    public LoginValidator()
    {
        RuleFor(x => x.Email).NotEmpty().EmailAddress();
        RuleFor(x => x.Password).NotEmpty();
    }
}

/// <summary>Обрабатывает регистрацию пользователя и первоначальную выдачу токенов.</summary>
public sealed class RegisterHandler(IUserRepository users, IRefreshTokenRepository refreshTokens, IPasswordService passwords,
    ITokenService tokens, IUnitOfWork uow, IClock clock) : IRequestHandler<RegisterCommand, Result<AuthResponse>>
{
    /// <inheritdoc />
    public async Task<Result<AuthResponse>> Handle(RegisterCommand command, CancellationToken ct)
    {
        var email = User.NormalizeEmail(command.Email);
        if (await users.GetByEmailAsync(email, ct) is not null)
        {
            return Errors.Conflict<AuthResponse>("auth.email_exists", "A user with this email already exists.");
        }

        var user = User.Create(email, command.DisplayName, passwords.Hash(command.Password));
        await users.AddAsync(user, ct);
        var created = tokens.CreateRefreshToken();
        await refreshTokens.AddAsync(RefreshToken.Create(user.Id, created.Hash, created.ExpiresAt, clock.UtcNow), ct);
        await uow.SaveChangesAsync(ct);
        return Result<AuthResponse>.Success(new AuthResponse(
            user.Id,
            user.DisplayName,
            tokens.CreateAccessToken(user),
            created.RawToken,
            created.ExpiresAt));
    }
}

/// <summary>Обрабатывает аутентификацию пользователя по паролю.</summary>
public sealed class LoginHandler(IUserRepository users, IRefreshTokenRepository refreshTokens, IPasswordService passwords,
    ITokenService tokens, IUnitOfWork uow, IClock clock) : IRequestHandler<LoginCommand, Result<AuthResponse>>
{
    /// <inheritdoc />
    public async Task<Result<AuthResponse>> Handle(LoginCommand command, CancellationToken ct)
    {
        var user = await users.GetByEmailAsync(User.NormalizeEmail(command.Email), ct);
        if (user is null || !user.IsActive || !passwords.Verify(user.PasswordHash, command.Password))
        {
            return Result<AuthResponse>.Failure(ErrorType.Unauthorized, "auth.invalid_credentials", "Invalid email or password.");
        }

        var created = tokens.CreateRefreshToken();
        await refreshTokens.AddAsync(RefreshToken.Create(user.Id, created.Hash, created.ExpiresAt, clock.UtcNow), ct);
        await uow.SaveChangesAsync(ct);
        return Result<AuthResponse>.Success(new AuthResponse(
            user.Id,
            user.DisplayName,
            tokens.CreateAccessToken(user),
            created.RawToken,
            created.ExpiresAt));
    }
}

/// <summary>Обрабатывает одноразовую ротацию refresh token.</summary>
public sealed class RefreshHandler(IUserRepository users, IRefreshTokenRepository refreshTokens, ITokenService tokens,
    IUnitOfWork uow, IClock clock) : IRequestHandler<RefreshCommand, Result<AuthResponse>>
{
    /// <inheritdoc />
    public async Task<Result<AuthResponse>> Handle(RefreshCommand command, CancellationToken ct)
    {
        var current = await refreshTokens.GetByHashAsync(tokens.HashToken(command.RefreshToken), ct);
        if (current is null || !current.IsActive(clock.UtcNow))
        {
            return Result<AuthResponse>.Failure(
                ErrorType.Unauthorized,
                "auth.invalid_refresh_token",
                "Refresh token is invalid or expired.");
        }

        var user = await users.GetByIdAsync(current.UserId, ct);
        if (user is null || !user.IsActive)
        {
            return Errors.Unauthorized<AuthResponse>();
        }

        var created = tokens.CreateRefreshToken();
        var replacement = RefreshToken.Create(user.Id, created.Hash, created.ExpiresAt, clock.UtcNow);
        current.Revoke(clock.UtcNow, replacement.Id);
        await refreshTokens.AddAsync(replacement, ct);
        await uow.SaveChangesAsync(ct);
        return Result<AuthResponse>.Success(new AuthResponse(
            user.Id,
            user.DisplayName,
            tokens.CreateAccessToken(user),
            created.RawToken,
            created.ExpiresAt));
    }
}

/// <summary>Обрабатывает идемпотентный отзыв refresh token.</summary>
public sealed class RevokeHandler(IRefreshTokenRepository refreshTokens, ITokenService tokens, IUnitOfWork uow, IClock clock)
    : IRequestHandler<RevokeCommand, Result<bool>>
{
    /// <inheritdoc />
    public async Task<Result<bool>> Handle(RevokeCommand command, CancellationToken ct)
    {
        var token = await refreshTokens.GetByHashAsync(tokens.HashToken(command.RefreshToken), ct);
        if (token is null || !token.IsActive(clock.UtcNow))
        {
            return Result<bool>.Success(true);
        }

        token.Revoke(clock.UtcNow);
        await uow.SaveChangesAsync(ct);
        return Result<bool>.Success(true);
    }
}
