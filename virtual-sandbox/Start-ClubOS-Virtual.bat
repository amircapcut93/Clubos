@echo off
title ClubOS Virtual Sandbox v4 (ALPHA FITNESS GYM)
cd /d "%~dp0"
echo Starting ClubOS Virtual Sandbox v4 on http://127.0.0.1:43880 ...
start "" http://127.0.0.1:43880
python clubos_virtual_server.py --host 127.0.0.1 --port 43880
pause
