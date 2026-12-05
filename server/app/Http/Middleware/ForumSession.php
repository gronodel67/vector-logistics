<?php

namespace App\Http\Middleware;

use App\Forum\ForumAccess;
use App\Forum\ForumInbox;
use Closure;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\URL;
use Illuminate\Support\Facades\View;
use Symfony\Component\HttpFoundation\Response;

final class ForumSession
{
    public function handle(Request $request, Closure $next, string $mode = 'public'): Response
    {
        abort_unless(config('online.features.forum'), 404);
        if ($mode === 'feature') {
            return $next($request);
        }
        if ($request->route('locale')) {
            app()->setLocale($request->route('locale'));
            $request->session()->put('portal_locale', app()->getLocale());
        }
        URL::defaults(['locale' => app()->getLocale()]);
        $user = ForumAccess::identity($request);
        $request->setUserResolver(static fn () => $user);
        if ($user && ! $request->routeIs('forum.rules', 'forum.sanctions') &&
            ForumAccess::sanctions($user->id)->where('kind', 'ban')->exists()) {
            abort(403, __('forum.banned'));
        }
        if ($mode === 'staff') {
            abort_unless($user && ForumAccess::validStaff($user) && ForumAccess::grants($user)->exists(), 403);
        }
        if ($mode !== 'public' && ! $user?->email_verified_at) {
            if ($request->expectsJson()) {
                abort($user ? 403 : 401, __('forum.sign_in'));
            }
            if ($request->isMethod('GET') && $request->routeIs('forum.*')) {
                $request->session()->put('forum_return', $request->getPathInfo());
            }

            return redirect($user ? '/account' : '/account/login')->header('Cache-Control', 'no-store');
        }
        if ($mode === 'write') {
            abort_unless(config('online.features.forum_write'), 403, __('forum.read_only'));
        }
        if ($request->isMethod('GET') && ! $request->expectsJson() && $user?->email_verified_at) {
            View::share('forumUnread', app(ForumInbox::class)->visible($user->id)->whereNull('n.read_at')->count());
        }
        $response = $next($request);
        $response->headers->set('Cache-Control', 'no-store');

        return $response;
    }
}
