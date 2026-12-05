<?php

namespace App\Http;

use Illuminate\Auth\Access\AuthorizationException;
use Illuminate\Auth\AuthenticationException;
use Illuminate\Database\Eloquent\ModelNotFoundException;
use Illuminate\Http\Exceptions\PostTooLargeException;
use Illuminate\Http\JsonResponse;
use Illuminate\Http\Request;
use Illuminate\Validation\ValidationException;
use Symfony\Component\HttpKernel\Exception\HttpException;
use Symfony\Component\HttpKernel\Exception\HttpExceptionInterface;
use Throwable;

final class ApiErrors extends HttpException
{
    public function __construct(int $status, public readonly string $errorCode, public readonly array $details = [])
    {
        parent::__construct($status);
    }

    public static function envelope(Throwable $error, Request $request): JsonResponse
    {
        $status = match (true) {
            $error instanceof HttpExceptionInterface => $error->getStatusCode(),
            $error instanceof AuthenticationException => 401,
            $error instanceof AuthorizationException => $error->status() ?? 403,
            $error instanceof ModelNotFoundException => 404,
            $error instanceof ValidationException => 422,
            $error instanceof PostTooLargeException => 413,
            default => 500,
        };
        $code = $error instanceof self ? $error->errorCode : match ($status) {
            401 => 'sign_in_required',
            403 => 'forbidden',
            404 => 'not_found',
            405 => 'method_not_allowed',
            409 => 'state_conflict',
            412 => 'revision_conflict',
            413 => 'size_limit',
            422 => 'invalid_data',
            428 => 'precondition_required',
            429 => 'rate_limited',
            503 => 'service_unavailable',
            default => 'request_failed',
        };
        $details = match (true) {
            $error instanceof self => $error->details,
            $error instanceof ValidationException => ['fields' => array_keys($error->errors())],
            default => [],
        };

        return response()->json(['error' => [
            'code' => $code,
            'requestId' => $request->attributes->get('requestId'),
            'details' => (object) $details,
        ]], $status, $error instanceof HttpExceptionInterface ? $error->getHeaders() : []);
    }
}
