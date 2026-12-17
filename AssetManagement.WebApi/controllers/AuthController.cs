using System.Net;
using System.Text.RegularExpressions;
using Asp.Versioning;
using AssetManagement.Models.Request.Dto;
using AssetManagement.Models.Response.Api;
using AssetManagement.Repositories.IRepos;
using AssetManagement.Utilities;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace AssetManagement.WebApi.controllers
{
    [ApiController]
    [Route("api/v{version:apiVersion}/auth")]
    [ApiVersion("1.0")]
    public class AuthController : ControllerBase
    {
        private readonly IUnitOfWork _unitOfWork;
        public AuthController(IUnitOfWork unitOfWork)
        {
            _unitOfWork = unitOfWork;
        }
        [HttpPost]
        [Route("login")]
        public async Task<ApiResponse> Login(LoginRequestDto request)
        {
            var response = await _unitOfWork.Auth.Login(request);
            return response;
        }

        [HttpPost]
        [Route("registration")]
        [Authorize(Roles = $"{RolesVariable.ADMIN},{RolesVariable.MANAGER}")]
        public async Task<ApiResponse> Registration(RegistrationReqDto request)
        {
            var response = new ApiResponse();

            if (string.IsNullOrWhiteSpace(request.NidNumber))
            {
                response.Success = false;
                response.StatusCode = HttpStatusCode.BadRequest;
                response.Message = "NID number cannot be empty or null.";
                return response;
            }

            var isUniqueUser = await _unitOfWork.Auth.IsUniqueUserAsync(request.NidNumber);
            if (!isUniqueUser)
            {
                response.Success = false;
                response.StatusCode = HttpStatusCode.Conflict;
                response.Message = "User already exists with this Nid number";
                return response;
            }
            if (request.UserName == null || request.UserName == "" || request.Password == null || request.Password == "")
            {
                response.Success = false;
                response.StatusCode = HttpStatusCode.BadRequest;
                response.Message = "User name and password can not be empty or null.";
                return response;
            }
            var PasswordRegex = @"^(?=(.*[A-Z]))(?=(.*\d))(?=(.*\W))(?=.{6,})[A-Za-z\d\W]*$";
            var regex = new Regex(PasswordRegex);
            var validPassword = regex.IsMatch(request.Password);
            if (!validPassword)
            {
                response.Success = false;
                response.StatusCode = HttpStatusCode.BadRequest;
                response.Message = "Password must be at least 6 characters long, include at least one uppercase letter, one digit, and one non-alphanumeric character.";
                return response;
            }
            response = await _unitOfWork.Auth.Registration(request);
            await _unitOfWork.Save();

            return response;
        }

        [HttpPost]
        [Route("reset-credentials")]
        [Authorize(Roles = $"{RolesVariable.ADMIN},{RolesVariable.MANAGER}")]
        public async Task<ApiResponse> ResetPassword([FromBody] ResetPassReqDto request)
        {
            return await _unitOfWork.Auth.ResetPassword(request);
        }

        [HttpPost]
        [Route("update-credentials")]
        [Authorize(Roles = $"{RolesVariable.ADMIN},{RolesVariable.MANAGER}")]
        public async Task<ApiResponse> UpdatePassword([FromBody] UpdatePassReqDto request)
        {
            var response = new ApiResponse();
            if (request.NewPassword != request.ConfirmPassword)
            {
                response.Success = false;
                response.StatusCode = HttpStatusCode.NotAcceptable;
                response.Message = "Password does not match";
                return response;
            }
            var res = await _unitOfWork.Auth.UpdatePassword(request);
            await _unitOfWork.Save();
            response = res;
            return response;
        }


    }
}