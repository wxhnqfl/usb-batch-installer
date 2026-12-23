@echo off
:: ============================================================
::  Self-bootstrap launcher (calls PowerShell for .NET detection)
::  PowerShell handles Unicode natively - no encoding issues
:: ============================================================
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0bootstrap.ps1"
