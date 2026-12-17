using System.Net;
using System.Security.Claims;
using System.Text;
using AssetManagement.Database.data;
using AssetManagement.Models.db;
using AssetManagement.Models.Request.Dto;
using AssetManagement.Models.Response.Api;
using AssetManagement.Models.Response.Dto;
using AssetManagement.Repositories.IRepos.IAuth;
using AssetManagement.Repositories.IRepos.IImageUpload;
using AssetManagement.Utilities;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace AssetManagement.Repositories.Repos.Auth
{
    public class AuthRepository : IAuthRepository
    {
        private readonly AssetManagementDbContext _context;
        private readonly UserManager<ApplicationUser> _userManager;
        private readonly IImageUploadRepository _imageUpload;
        private readonly ILogger<AuthRepository> _logger;
        private readonly string _secretKey;

        public AuthRepository(
            AssetManagementDbContext context,
            UserManager<ApplicationUser> userManager,
            IImageUploadRepository imageUpload,
            ILogger<AuthRepository> logger,
            string secretKey)
        {
            _context = context;
            _userManager = userManager;
            _imageUpload = imageUpload;
            _logger = logger;
            _secretKey = secretKey;
        }

        public async Task<bool> IsUniqueUserAsync(string? nidNumber)
        {
            if (string.IsNullOrWhiteSpace(nidNumber) || _context.ApplicationUsers == null)
            {
                return false;
            }

            return !await _context.ApplicationUsers
                .AsNoTracking()
                .AnyAsync(u => u.NidNumber == nidNumber);
        }

        public async Task<ApiResponse> Login(LoginRequestDto request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.UserName) ||
                string.IsNullOrWhiteSpace(request.Password))
            {
                return CreateErrorResponse(HttpStatusCode.BadRequest, "Username or password is incorrect.");
            }

            try
            {
                var user = await _userManager.FindByNameAsync(request.UserName);
                if (user == null || !await _userManager.CheckPasswordAsync(user, request.Password))
                {
                    return CreateErrorResponse(HttpStatusCode.BadRequest, "Username or password is incorrect!");
                }

                var keyBytes = Encoding.UTF8.GetBytes(_secretKey);
                if (keyBytes.Length < 32)
                {
                    _logger.LogError("JWT SecretKey is missing or shorter than 32 bytes.");
                    return CreateErrorResponse(HttpStatusCode.InternalServerError, "Authentication configuration error.");
                }

                var roles = await _userManager.GetRolesAsync(user);
                var claims = new List<Claim>
                {
                    new(ClaimTypes.NameIdentifier, user.Id),
                    new(ClaimTypes.Name, user.UserName ?? string.Empty)
                };
                foreach (var role in roles)
                {
                    claims.Add(new Claim(ClaimTypes.Role, role));
                }

                var tokenExpire = request.RememberMe
                    ? DateTime.UtcNow.AddDays(30)
                    : DateTime.UtcNow.AddMinutes(30);

                var tokenDescriptor = new SecurityTokenDescriptor
                {
                    Subject = new ClaimsIdentity(claims),
                    Expires = tokenExpire,
                    SigningCredentials = new SigningCredentials(
                        new SymmetricSecurityKey(keyBytes),
                        SecurityAlgorithms.HmacSha256Signature)
                };

                var tokenHandler = new JsonWebTokenHandler();
                var loginRes = new LoginResponseDto
                {
                    UserId = user.Id,
                    UserRole = roles.FirstOrDefault() ?? string.Empty,
                    Token = tokenHandler.CreateToken(tokenDescriptor),
                    TokenExpire = tokenExpire
                };

                return new ApiResponse
                {
                    Success = true,
                    StatusCode = HttpStatusCode.OK,
                    Message = "Login Successful",
                    Result = loginRes
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error during login for user {UserName}.", request.UserName);
                return CreateErrorResponse(HttpStatusCode.InternalServerError, "An error occurred while processing your login request.");
            }
        }

        public async Task<ApiResponse> Registration(RegistrationReqDto request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.UserName) ||
                string.IsNullOrWhiteSpace(request.Password) ||
                string.IsNullOrWhiteSpace(request.NidNumber))
            {
                return CreateErrorResponse(HttpStatusCode.BadRequest, "Username, password, and NID number are required.");
            }

            if (!int.TryParse(request.Active, out var activeStatus))
            {
                return CreateErrorResponse(HttpStatusCode.BadRequest, "Active status must be a valid integer.");
            }

            string? profilePicUrl = null;
            string? nidPicUrl = null;

            try
            {
                if (request.ProfilePicUrl != null)
                {
                    profilePicUrl = await _imageUpload.ImageUpload(request.ProfilePicUrl);
                }

                if (request.NidPicUrl != null)
                {
                    nidPicUrl = await _imageUpload.ImageUpload(request.NidPicUrl);
                }

                var user = new ApplicationUser
                {
                    Name = request.Name,
                    UserName = request.UserName,
                    PhoneNumber = request.PhoneNumber,
                    Email = request.Email,
                    Address = request.Address,
                    NidNumber = request.NidNumber,
                    ProfilePicUrl = profilePicUrl,
                    NidPicUrl = nidPicUrl,
                    Active = activeStatus,
                    CreatedDate = DateTime.UtcNow,
                    UpdatedDate = DateTime.UtcNow
                };

                var result = await _userManager.CreateAsync(user, request.Password);
                if (!result.Succeeded)
                {
                    CleanupUploadedImages(profilePicUrl, nidPicUrl);
                    return CreateIdentityErrorResponse(HttpStatusCode.BadRequest, result.Errors);
                }

                var roleResult = await _userManager.AddToRoleAsync(user, RolesVariable.MANAGER);
                if (!roleResult.Succeeded)
                {
                    await _userManager.DeleteAsync(user);
                    CleanupUploadedImages(profilePicUrl, nidPicUrl);
                    return CreateIdentityErrorResponse(HttpStatusCode.InternalServerError, roleResult.Errors);
                }

                return new ApiResponse
                {
                    Success = true,
                    StatusCode = HttpStatusCode.Created,
                    Message = "User created successfully."
                };
            }
            catch (ArgumentException ex)
            {
                CleanupUploadedImages(profilePicUrl, nidPicUrl);
                return CreateErrorResponse(HttpStatusCode.BadRequest, ex.Message);
            }
            catch (InvalidOperationException ex)
            {
                CleanupUploadedImages(profilePicUrl, nidPicUrl);
                return CreateErrorResponse(HttpStatusCode.BadRequest, ex.Message);
            }
            catch (Exception ex)
            {
                CleanupUploadedImages(profilePicUrl, nidPicUrl);
                _logger.LogError(ex, "Unexpected error during registration for user {UserName}.", request.UserName);
                return CreateErrorResponse(HttpStatusCode.InternalServerError, "An error occurred while creating the user.");
            }
        }

        public Task<ApiResponse> ResetPassword(ResetPassReqDto request)
        {
            return Task.FromResult(CreateErrorResponse(HttpStatusCode.NotImplemented, "Password reset is not yet implemented."));
        }

        public async Task<ApiResponse> UpdatePassword(UpdatePassReqDto request)
        {
            if (request == null ||
                string.IsNullOrWhiteSpace(request.Id) ||
                string.IsNullOrWhiteSpace(request.OldPassword) ||
                string.IsNullOrWhiteSpace(request.NewPassword))
            {
                return CreateErrorResponse(HttpStatusCode.BadRequest, "User ID, old password, and new password are required.");
            }

            try
            {
                var user = await _userManager.FindByIdAsync(request.Id);
                if (user == null)
                {
                    return CreateErrorResponse(HttpStatusCode.NotFound, "User not found.");
                }

                var result = await _userManager.ChangePasswordAsync(user, request.OldPassword, request.NewPassword);
                if (!result.Succeeded)
                {
                    return CreateIdentityErrorResponse(HttpStatusCode.BadRequest, result.Errors);
                }

                return new ApiResponse
                {
                    Success = true,
                    StatusCode = HttpStatusCode.OK,
                    Message = "Password update successful."
                };
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Unexpected error while updating password for user {UserId}.", request.Id);
                return CreateErrorResponse(HttpStatusCode.InternalServerError, "An error occurred while updating the password.");
            }
        }

        private void CleanupUploadedImages(params string?[] imageUrls)
        {
            foreach (var imageUrl in imageUrls)
            {
                if (!string.IsNullOrWhiteSpace(imageUrl))
                {
                    _imageUpload.ImageDelete(imageUrl);
                }
            }
        }

        private static ApiResponse CreateErrorResponse(HttpStatusCode statusCode, string message, object? error = null) =>
            new()
            {
                Success = false,
                StatusCode = statusCode,
                Message = message,
                Error = error
            };

        private static ApiResponse CreateIdentityErrorResponse(HttpStatusCode statusCode, IEnumerable<IdentityError> errors)
        {
            var errorList = errors.ToList();
            var message = string.Join("; ", errorList.Select(e => e.Description));
            return CreateErrorResponse(statusCode, message, errorList);
        }
    }
}