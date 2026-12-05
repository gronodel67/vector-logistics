<?php

namespace App\Http\Middleware;

use App\Http\ApiErrors;
use Closure;
use Illuminate\Http\Request;
use Symfony\Component\HttpFoundation\Response;

final class OnlineFeature
{
    public function handle(Request $request, Closure $next, string ...$features): Response
    {
        foreach ($features as $feature) {
            if (! config('online.features.'.$feature)) {
                throw new ApiErrors(503, 'feature_unavailable');
            }
        }

        return $next($request);
    }
}
