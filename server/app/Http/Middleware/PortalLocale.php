<?php

namespace App\Http\Middleware;

use Closure;
use Illuminate\Http\Request;
use Symfony\Component\HttpFoundation\Response;

final class PortalLocale
{
    public function handle(Request $request, Closure $next): Response
    {
        $private = $request->is('account', 'account/*', 'admin', 'admin/*');
        if ($private) {
            $locale = $request->query('lang');
            if (in_array($locale, ['ru', 'en'], true)) $request->session()->put('portal_locale', $locale);
            app()->setLocale($request->session()->get('portal_locale', $request->getPreferredLanguage(['ru', 'en'])));
        }

        $response = $next($request);
        if ($private) $response->headers->set('Cache-Control', 'no-store');

        return $response;
    }
}
