<?php

namespace App\Http\Middleware;

use App\Http\ApiErrors;
use Closure;
use Illuminate\Http\Request;
use Laravel\Sanctum\PersonalAccessToken;
use Symfony\Component\HttpFoundation\Response;

final class GameAccount
{
    public function handle(Request $request, Closure $next, string $state = 'verified'): Response
    {
        $user = $request->user();
        if (! $user || $user->closed_at || ! ($user->currentAccessToken() instanceof PersonalAccessToken) || ! $user->tokenCan('game')) {
            throw new ApiErrors(401, 'sign_in_required');
        }
        if ($state === 'verified' && ! $user->email_verified_at) {
            throw new ApiErrors(403, 'verification_required');
        }

        return $next($request);
    }
}
