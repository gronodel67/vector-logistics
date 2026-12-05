<?php

use App\Http\ApiErrors;
use App\Http\Controllers\Readiness;
use App\Http\Middleware\ApiRequest;
use App\Http\Middleware\PortalLocale;
use Illuminate\Foundation\Application;
use Illuminate\Foundation\Configuration\Exceptions;
use Illuminate\Foundation\Configuration\Middleware;
use Illuminate\Http\Request;
use Illuminate\Support\Facades\Route;

return Application::configure(basePath: dirname(__DIR__))
    ->withRouting(
        web: __DIR__.'/../routes/web.php',
        api: __DIR__.'/../routes/api.php',
        commands: __DIR__.'/../routes/console.php',
        apiPrefix: 'api/v1',
        then: function (): void {
            Route::get('/app-ready', Readiness::class);
        },
    )
    ->withMiddleware(function (Middleware $middleware): void {
        $middleware->prepend(ApiRequest::class);
        $middleware->appendToGroup('web', PortalLocale::class);
        $middleware->redirectGuestsTo(fn (Request $request) => $request->is('api/*') ? null : '/account/login');
    })
    ->withExceptions(function (Exceptions $exceptions): void {
        $exceptions->shouldRenderJsonWhen(fn (Request $request) => $request->is('api/*') || $request->expectsJson());
        $exceptions->render(function (Throwable $error, Request $request) {
            if ($request->routeIs('forum.*') && $error instanceof \Symfony\Component\HttpKernel\Exception\HttpExceptionInterface &&
                config('online.features.forum') && ! $request->expectsJson()) {
                $status = $error->getStatusCode();
                $label = match ($status) {
                    403 => 'forbidden', 404 => 'missing', 409 => 'conflict', 419 => 'expired', 429 => 'rate_limit',
                    default => null,
                };
                if ($label) {
                    return response()->view('forum.error', [
                        'message' => in_array($status, [403,409], true) && $error->getMessage() !== '' ? $error->getMessage() : __('forum.'.$label),
                        'status' => $status,
                    ], $status, $error->getHeaders());
                }
            }
            return $request->is('api/*', 'account/ops/*') ? ApiErrors::envelope($error, $request) : null;
        });
        $exceptions->dontFlash(['invite', 'token', 'otp', 'code', 'factor', 'access']);
        $exceptions->respond(function (\Symfony\Component\HttpFoundation\Response $response) {
            if (request()->is('account', 'account/*', 'admin', 'admin/*', 'ru/forum', 'ru/forum/*', 'en/forum', 'en/forum/*')) {
                $response->headers->set('Cache-Control', 'no-store');
            }
            return $response;
        });
        $exceptions->report(function (Throwable $error) {
            if (request()->is('api/*', 'account', 'account/*', 'admin', 'admin/*', 'ru/forum', 'ru/forum/*', 'en/forum', 'en/forum/*')) {
                // SQL queries and exception messages can contain submitted values.
                logger()->error('online_exception', ['class' => $error::class, 'requestId' => request()->attributes->get('requestId')]);
                return false;
            }
        });
    })->create();
