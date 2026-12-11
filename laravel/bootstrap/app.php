<?php

use Illuminate\Foundation\Application;
use Illuminate\Foundation\Configuration\Exceptions;
use Illuminate\Foundation\Configuration\Middleware;
use Illuminate\Http\Request;

$app = Application::configure(basePath: dirname(__DIR__))
    ->withRouting(
        web: __DIR__.'/../routes/web.php',
        commands: __DIR__.'/../routes/console.php',
        health: '/up',
    )
    ->withMiddleware(function (Middleware $middleware): void {
        // Every request, Livewire's included: this PC only (see LocalOnly).
        $middleware->append(\App\Http\Middleware\LocalOnly::class);
    })
    ->withExceptions(function (Exceptions $exceptions): void {
        $exceptions->shouldRenderJsonWhen(
            fn (Request $request) => $request->is('api/*') || $request->expectsJson(),
        );
    })->create();

// The desktop window keeps logs, sessions, compiled views and Laravel's compiled package lists with the player's
// data, so the app's own folder can stay read only (for example under Program Files). The providers list was read
// from bootstrap/ above already.
if (is_string($storage = getenv('LARAVEL_STORAGE_PATH')) && $storage !== '') {
    $app->useStoragePath($storage);
    $cache = $storage.DIRECTORY_SEPARATOR.'bootstrap';
    if (is_dir($cache.DIRECTORY_SEPARATOR.'cache') || @mkdir($cache.DIRECTORY_SEPARATOR.'cache', 0777, true)) {
        $app->useBootstrapPath($cache);
    }
}

return $app;
