@echo off
rem Starts a local image server for the Chunk Generator's custom textures, with tileable output,
rem using the program and the Z-Image Turbo model that GenerativeWorkbench installs.
rem Usage: start-texture-server.cmd "path\to\GenerativeWorkbench\ImageGen" [port]
setlocal
set "IMAGEGEN=%~1"
if "%IMAGEGEN%"=="" set "IMAGEGEN=%CHUNKGEN_IMAGEGEN%"
set "PORT=%~2"
if "%PORT%"=="" set "PORT=8197"
if not exist "%IMAGEGEN%\stable-diffusion.cpp\sd-server.exe" (
    echo Give the ImageGen folder of GenerativeWorkbench, for example:
    echo   %~nx0 "C:\GenerativeWorkbench\ImageGen"
    pause
    exit /b 1
)
set "M=%IMAGEGEN%\models"
"%IMAGEGEN%\stable-diffusion.cpp\sd-server.exe" --diffusion-model "%M%\diffusion_models\z_image_turbo-Q4_K.gguf" --llm "%M%\text_encoders\Qwen3-4B-Instruct-2507-Q4_K_M.gguf" --vae "%M%\vae\z-image-ae.safetensors" --listen-ip 127.0.0.1 --listen-port %PORT% --offload-to-cpu --circular
if errorlevel 1 pause
