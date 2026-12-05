<?php

namespace App\Http\Middleware;

use Closure;
use Illuminate\Http\Request;
use Illuminate\Support\Str;
use Symfony\Component\HttpFoundation\Response;

final class ApiRequest
{
    public function handle(Request $request, Closure $next): Response
    {
        if (! $request->is('api/*')) {
            return $next($request);
        }

        $started = hrtime(true);
        $id = 'req_'.Str::uuid();
        $request->attributes->set('requestId', $id);
        $locale = $request->getPreferredLanguage(config('online.locales')) ?? config('app.locale');
        app()->setLocale($locale);

        $response = $next($request);
        if (! $request->attributes->get('publicCache') || $response->getStatusCode() >= 400) {
            $response->headers->set('Cache-Control', $request->is('api/v1/leaderboard*', 'api/v1/me/leaderboard*') ? 'private, no-store' : 'no-store');
        }
        $response->headers->set('X-Request-ID', $id);
        logger()->info('api_request', [
            'requestId' => $id,
            'route' => $request->route()?->uri(),
            'status' => $response->getStatusCode(),
            'ms' => round((hrtime(true) - $started) / 1e6, 2),
        ]);

        return $response;
    }
}
