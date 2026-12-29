using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.OpenApi.Models;

namespace WorkSpace
{
    public class Program
    {
        public static void Main(string[] args)
        {
            var builder = WebApplication.CreateBuilder(args);

            // Add services to the container.

            builder.Services.AddControllers()
                .AddJsonOptions(options => options.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()));
            // Lỗi dữ liệu đầu vào cũng trả dạng { "message": "..." }
            builder.Services.Configure<ApiBehaviorOptions>(options =>
                options.InvalidModelStateResponseFactory = _ =>
                    new BadRequestObjectResult(new { message = "Dữ liệu gửi lên không hợp lệ." }));
            // Learn more about configuring Swagger/OpenAPI at https://aka.ms/aspnetcore/swashbuckle
            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen(options =>
            {
                options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Type = SecuritySchemeType.Http,
                    Scheme = "bearer",
                    BearerFormat = "JWT",
                });
                options.AddSecurityRequirement(new OpenApiSecurityRequirement
                {
                    [new OpenApiSecurityScheme
                    {
                        Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" },
                    }] = Array.Empty<string>(),
                });
            });

            // Cơ sở dữ liệu PostgreSQL (EF Core + Npgsql), tên bảng và cột snake_case
            builder.Services.AddWorkSpaceDatabase(builder.Configuration);

            // Xác thực JWT và dịch vụ tài khoản
            builder.Services.AddWorkSpaceAuth(builder.Configuration);

            // Tổ chức và lời mời
            builder.Services.AddScoped<WorkSpace.Services.OrganizationService>();
            builder.Services.AddScoped<WorkSpace.Services.InvitationService>();
            builder.Services.AddScoped<WorkSpace.Services.ProjectService>();

            // Nhật ký thao tác
            builder.Services.AddHttpContextAccessor();
            builder.Services.AddScoped<WorkSpace.Services.IAuditService, WorkSpace.Services.AuditService>();

            // Hồ sơ cá nhân
            builder.Services.AddScoped<WorkSpace.Services.ProfileService>();

            // Công việc và Kanban realtime
            builder.Services.AddScoped<WorkSpace.Services.TaskService>();
            builder.Services.AddSignalR();

            // Báo cáo dự án
            builder.Services.AddScoped<WorkSpace.Services.ReportService>();

            // Tệp đính kèm
            builder.Services.AddSingleton<WorkSpace.Services.IFileStorage, WorkSpace.Services.LocalFileStorage>();
            builder.Services.AddScoped<WorkSpace.Services.AttachmentService>();

            WorkSpace.Extensions.WebSecurityExtensions.AddWorkSpaceWebSecurity(builder.Services, builder.Configuration);
            var app = builder.Build();

            // Configure the HTTP request pipeline.
            if (app.Environment.IsDevelopment())
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            app.UseHttpsRedirection();
            app.UseRouting();
            app.UseCors();
            app.UseRateLimiter();
            app.UseAuthentication();
            app.UseAuthorization();

            app.MapControllers();
            app.MapHub<WorkSpace.Hubs.BoardHub>("/api/v1/hubs/board");

            app.Run();
        }
    }
}
