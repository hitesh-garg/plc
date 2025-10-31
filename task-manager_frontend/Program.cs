using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using System.Security.Claims;
using System.Text;

var builder = WebApplication.CreateBuilder(args);

// Configuration
var jwtKey = builder.Configuration["Jwt:Key"] ?? 
    "YourSuperSecretKeyForDevelopmentThatIsAtLeast32CharactersLong!";

// Add services
builder.Services.AddDbContext<AppDbContext>(options =>
    options.UseInMemoryDatabase("ProjectManager")); // Or UseSqlite for SQLite

builder.Services.AddScoped<IAuthService, AuthService>();
builder.Services.AddScoped<IProjectService, ProjectService>();
builder.Services.AddScoped<ITaskService, TaskService>();

// JWT Authentication
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(options =>
    {
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidateAudience = true,
            ValidateLifetime = true,
            ValidateIssuerSigningKey = true,
            ValidIssuer = builder.Configuration["Jwt:Issuer"] ?? "ProjectManagerAPI",
            ValidAudience = builder.Configuration["Jwt:Audience"] ?? "ProjectManagerClient",
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwtKey))
        };
    });

builder.Services.AddAuthorization();

// CORS
builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowReact", policy =>
    {
        policy.WithOrigins("http://localhost:3000", "http://localhost:5173")
              .AllowAnyHeader()
              .AllowAnyMethod();
    });
});

builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    {
        Description = "JWT Authorization header using the Bearer scheme",
        Name = "Authorization",
        In = ParameterLocation.Header,
        Type = SecuritySchemeType.ApiKey,
        Scheme = "Bearer"
    });

    c.AddSecurityRequirement(new OpenApiSecurityRequirement
    {
        {
            new OpenApiSecurityScheme
            {
                Reference = new OpenApiReference
                {
                    Type = ReferenceType.SecurityScheme,
                    Id = "Bearer"
                }
            },
            Array.Empty<string>()
        }
    });
});

var app = builder.Build();

if (app.Environment.IsDevelopment())
{
    app.UseSwagger();
    app.UseSwaggerUI();
}

app.UseCors("AllowReact");
app.UseAuthentication();
app.UseAuthorization();

// Helper to get user ID from claims
int GetUserId(ClaimsPrincipal user) => 
    int.Parse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "0");

// ============================================
// AUTH ENDPOINTS
// ============================================
app.MapPost("/api/v1/auth/register", async (IAuthService authService, RegisterDto dto) =>
{
    var result = await authService.Register(dto);
    return result != null 
        ? Results.Ok(result) 
        : Results.BadRequest("User already exists or invalid data");
})
.WithName("Register")
.WithOpenApi();

app.MapPost("/api/v1/auth/login", async (IAuthService authService, LoginDto dto) =>
{
    var result = await authService.Login(dto);
    return result != null 
        ? Results.Ok(result) 
        : Results.Unauthorized();
})
.WithName("Login")
.WithOpenApi();

// ============================================
// PROJECT ENDPOINTS
// ============================================
app.MapGet("/api/v1/projects", async (IProjectService projectService, ClaimsPrincipal user) =>
{
    var userId = GetUserId(user);
    var projects = await projectService.GetUserProjects(userId);
    return Results.Ok(projects);
})
.RequireAuthorization()
.WithName("GetProjects")
.WithOpenApi();

app.MapGet("/api/v1/projects/{id}", async (IProjectService projectService, int id, ClaimsPrincipal user) =>
{
    var userId = GetUserId(user);
    var project = await projectService.GetProject(id, userId);
    return project != null ? Results.Ok(project) : Results.NotFound();
})
.RequireAuthorization()
.WithName("GetProject")
.WithOpenApi();

app.MapPost("/api/v1/projects", async (IProjectService projectService, CreateProjectDto dto, ClaimsPrincipal user) =>
{
    var userId = GetUserId(user);
    var project = await projectService.CreateProject(dto, userId);
    return project != null 
        ? Results.Created($"/api/v1/projects/{project.Id}", project)
        : Results.BadRequest();
})
.RequireAuthorization()
.WithName("CreateProject")
.WithOpenApi();

app.MapPut("/api/v1/projects/{id}", async (IProjectService projectService, int id, UpdateProjectDto dto, ClaimsPrincipal user) =>
{
    var userId = GetUserId(user);
    var project = await projectService.UpdateProject(id, dto, userId);
    return project != null ? Results.Ok(project) : Results.NotFound();
})
.RequireAuthorization()
.WithName("UpdateProject")
.WithOpenApi();

app.MapDelete("/api/v1/projects/{id}", async (IProjectService projectService, int id, ClaimsPrincipal user) =>
{
    var userId = GetUserId(user);
    var deleted = await projectService.DeleteProject(id, userId);
    return deleted ? Results.NoContent() : Results.NotFound();
})
.RequireAuthorization()
.WithName("DeleteProject")
.WithOpenApi();

// ============================================
// TASK ENDPOINTS
// ============================================
app.MapGet("/api/v1/projects/{projectId}/tasks", async (ITaskService taskService, int projectId, ClaimsPrincipal user) =>
{
    var userId = GetUserId(user);
    var tasks = await taskService.GetProjectTasks(projectId, userId);
    return Results.Ok(tasks);
})
.RequireAuthorization()
.WithName("GetTasks")
.WithOpenApi();

app.MapPost("/api/v1/projects/{projectId}/tasks", async (ITaskService taskService, int projectId, CreateTaskDto dto, ClaimsPrincipal user) =>
{
    var userId = GetUserId(user);
    var task = await taskService.CreateTask(projectId, dto, userId);
    return task != null 
        ? Results.Created($"/api/v1/tasks/{task.Id}", task)
        : Results.NotFound("Project not found");
})
.RequireAuthorization()
.WithName("CreateTask")
.WithOpenApi();

app.MapPut("/api/v1/tasks/{id}", async (ITaskService taskService, int id, UpdateTaskDto dto, ClaimsPrincipal user) =>
{
    var userId = GetUserId(user);
    var task = await taskService.UpdateTask(id, dto, userId);
    return task != null ? Results.Ok(task) : Results.NotFound();
})
.RequireAuthorization()
.WithName("UpdateTask")
.WithOpenApi();

app.MapDelete("/api/v1/tasks/{id}", async (ITaskService taskService, int id, ClaimsPrincipal user) =>
{
    var userId = GetUserId(user);
    var deleted = await taskService.DeleteTask(id, userId);
    return deleted ? Results.NoContent() : Results.NotFound();
})
.RequireAuthorization()
.WithName("DeleteTask")
.WithOpenApi();


app.MapPost("/api/v1/projects/{projectId}/schedule", async (
    AppDbContext context,
    int projectId,
    ScheduleRequestDto request,
    ClaimsPrincipal user) =>
{
    var userId = GetUserId(user);
    
    var project = await context.Projects
        .Include(p => p.Tasks)
        .FirstOrDefaultAsync(p => p.Id == projectId && p.UserId == userId);

    if (project == null) return Results.NotFound();

    var incompleteTasks = project.Tasks
        .Where(t => !t.IsCompleted)
        .OrderBy(t => t.DueDate ?? DateTime.MaxValue)
        .ToList();

    if (!incompleteTasks.Any())
        return Results.Ok(new { message = "All tasks completed!", schedule = Array.Empty<ScheduledTaskDto>() });

    var schedule = new List<ScheduledTaskDto>();
    var currentDate = request.StartDate;
    var availableHours = request.HoursPerDay;

    foreach (var task in incompleteTasks)
    {
        if (currentDate > request.EndDate) break;

        // Simple estimation: 2-4 hours per task based on complexity
        var estimatedHours = task.Title.Length > 50 ? 4 : 2;

        schedule.Add(new ScheduledTaskDto(
            task.Id,
            task.Title,
            currentDate,
            estimatedHours
        ));

        // Move to next available slot
        availableHours -= estimatedHours;
        if (availableHours <= 0)
        {
            currentDate = currentDate.AddDays(1);
            availableHours = request.HoursPerDay;
        }
    }

    return Results.Ok(new { schedule });
})
.RequireAuthorization()
.WithName("ScheduleTasks")
.WithOpenApi();

app.Run();