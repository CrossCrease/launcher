@echo off
rem CrossCrease, web edition: serves it on this PC only and opens it in the browser.
cd /d "%~dp0"
start "" http://127.0.0.1:8730
php artisan serve --host=127.0.0.1 --port=8730
