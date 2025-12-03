 Build and Pack Script for NuGet Packages
# This script builds the solution and creates NuGet packages

param(
    [string]$Configuration = "Release",
    [string]$OutputPath = ".\artifacts\packages"
)

Write-Host "Building DRC.ConstraintStore packages..." -ForegroundColor Green
Write-Host "Configuration: $Configuration" -ForegroundColor Cyan
Write-Host "Output Path: $OutputPath" -ForegroundColor Cyan
Write-Host ""

# Clean previous artifacts
if (Test-Path $OutputPath) {
    Write-Host "Cleaning previous artifacts..." -ForegroundColor Yellow
    Remove-Item -Path $OutputPath -Recurse -Force
}

# Create output directory
New-Item -ItemType Directory -Path $OutputPath -Force | Out-Null

# Restore dependencies
Write-Host "Restoring dependencies..." -ForegroundColor Yellow
dotnet restore
if ($LASTEXITCODE -ne 0) {
    Write-Host "Failed to restore dependencies" -ForegroundColor Red
    exit $LASTEXITCODE
}

# Build solution
Write-Host "Building solution..." -ForegroundColor Yellow
dotnet build --configuration $Configuration --no-restore
if ($LASTEXITCODE -ne 0) {
    Write-Host "Build failed" -ForegroundColor Red
    exit $LASTEXITCODE
}

# Run tests
Write-Host "Running tests..." -ForegroundColor Yellow
dotnet test --configuration $Configuration --no-build --verbosity minimal
if ($LASTEXITCODE -ne 0) {
    Write-Host "Tests failed" -ForegroundColor Red
    exit $LASTEXITCODE
}

# Pack projects
Write-Host "Creating NuGet packages..." -ForegroundColor Yellow

$projects = @(
    "src\ConstraintStore\ConstraintStore.csproj",
    "src\DRC.ConstraintStore.MySql\DRC.ConstraintStore.MySql.csproj",
    "src\DRC.ConstraintStore.PostgreSQL\DRC.ConstraintStore.PostgreSQL.csproj",
    "src\DRC.ConstraintStore.Sqlite\DRC.ConstraintStore.Sqlite.csproj",
    "src\DRC.ConstraintStore.SqlServer\DRC.ConstraintStore.SqlServer.csproj"
)

foreach ($project in $projects) {
    Write-Host "Packing $project..." -ForegroundColor Cyan
    dotnet pack $project --configuration $Configuration --no-build --output $OutputPath
    if ($LASTEXITCODE -ne 0) {
        Write-Host "Failed to pack $project" -ForegroundColor Red
        exit $LASTEXITCODE
    }
}

Write-Host ""
Write-Host "✓ All packages created successfully!" -ForegroundColor Green
Write-Host "Packages location: $OutputPath" -ForegroundColor Cyan
Write-Host ""

# List created packages
Write-Host "Created packages:" -ForegroundColor Green
Get-ChildItem -Path $OutputPath -Filter "*.nupkg" | ForEach-Object {
    Write-Host "  - $($_.Name)" -ForegroundColor White
}

Write-Host ""
Write-Host "To publish packages to NuGet.org, run:" -ForegroundColor Yellow
Write-Host "  dotnet nuget push `"$OutputPath\*.nupkg`" --api-key YOUR_API_KEY --source https://api.nuget.org/v3/index.json" -ForegroundColor White

