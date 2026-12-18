@echo off
title Hex Voice Assistant
powershell.exe -NoProfile -ExecutionPolicy Bypass -File "%~dp0Start-VoiceAssistant.ps1"
if errorlevel 1 pause
