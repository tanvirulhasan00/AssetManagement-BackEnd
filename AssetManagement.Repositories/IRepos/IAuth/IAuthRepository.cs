using AssetManagement.Models.Request.Dto;
using AssetManagement.Models.Response.Api;

namespace AssetManagement.Repositories.IRepos.IAuth
{
    public interface IAuthRepository
    {
        Task<bool> IsUniqueUserAsync(string? nidNumber);
        Task<ApiResponse> Login(LoginRequestDto request);
        Task<ApiResponse> Registration(RegistrationReqDto request);
        Task<ApiResponse> ResetPassword(ResetPassReqDto request);
        Task<ApiResponse> UpdatePassword(UpdatePassReqDto request);
    }
}