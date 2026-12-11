<?php

namespace App\Http\Middleware;

use Closure;
use Illuminate\Http\Request;
use Symfony\Component\HttpFoundation\Response;

/**
 * The web launcher can start programs on this PC, so it answers only this PC: the request must
 * come from 127.0.0.1 or ::1 and name this PC as its host (so a website cannot reach it through
 * a name that points here, "DNS rebinding").
 */
class LocalOnly
{
    public function handle(Request $request, Closure $next): Response
    {
        $host = strtolower($request->getHost());
        $local = in_array($request->ip(), ['127.0.0.1', '::1'], true);
        if (! $local || ! in_array($host, ['127.0.0.1', 'localhost', '[::1]', '::1'], true)) {
            abort(403, 'The CrossCrease web launcher answers this PC only.');
        }
        return $next($request);
    }
}
