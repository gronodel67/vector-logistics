<?php

namespace App\Http\Middleware;

use Closure;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Auth;
use Symfony\Component\HttpFoundation\Response;

final class EditorialSession
{
    public function handle(Request $request, Closure $next, string ...$roles): Response
    {
        $user = Auth::guard('web')->user();
        if (! $user || $user->closed_at || ! $user->email_verified_at ||
            $request->session()->get('editorial_epoch') !== (int) $user->session_epoch) {
            if ($request->session()->has('editorial_epoch')) {
                Auth::guard('web')->logout();
                $request->session()->invalidate();
                $request->session()->regenerateToken();
            }
            return redirect()->route('editor.login');
        }
        abort_unless(in_array($user->role, $roles, true), 403);

        return $next($request);
    }
}
