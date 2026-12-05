<?php

namespace App\Http\Middleware;

use App\Accounts\BrowserSessions;
use App\Http\ApiErrors;
use App\Models\User;
use Closure;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Symfony\Component\HttpFoundation\Response;

final class BrowserAccount
{
    public function handle(Request $request, Closure $next, string $state = 'verified'): Response
    {
        $user = self::identity($request);
        if (! $user) {
            if ($request->session()->has('account_epoch')) {
                Auth::guard('web')->logout();
                $request->session()->invalidate();
                $request->session()->regenerateToken();
            }
            if ($request->expectsJson()) throw new ApiErrors(401, 'sign_in_required');

            return redirect('/account/login')->header('Cache-Control', 'no-store');
        }
        $request->setUserResolver(static fn () => $user);
        if ($state === 'verified' && ! $user->email_verified_at) {
            if ($request->expectsJson()) throw new ApiErrors(403, 'verification_required');

            return redirect('/account?lang='.app()->getLocale())->header('Cache-Control', 'no-store');
        }

        return $next($request);
    }

    public static function identity(Request $request): ?User
    {
        if (! $request->session()->has('account_epoch')) {
            return null;
        }
        $user = Auth::guard('web')->user()?->fresh();

        return $user && $user->role === 'player' && ! $user->closed_at &&
            $request->session()->get('account_epoch') === (int) $user->session_epoch &&
            ! BrowserSessions::isRevoked($request->session()->getId()) ? $user : null;
    }
}
