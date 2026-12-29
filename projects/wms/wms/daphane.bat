@echo off
cd /d C:\inetpub\greaterWMS\wms
call venv\Scripts\activate.bat

:: Check if running under IIS (HTTP_PLATFORM_PORT set) or manually
if "%HTTP_PLATFORM_PORT%"=="" (
    echo HTTP_PLATFORM_PORT is not set. Using default port 8008 for testing.
    set HTTP_PLATFORM_PORT=8008
)

echo Starting Daphne on port %HTTP_PLATFORM_PORT%...
daphne -b 0.0.0.0 -p %HTTP_PLATFORM_PORT% greaterwms.asgi:application

:: Pause so the window doesn't close immediately if run manually
pause
