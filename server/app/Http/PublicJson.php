<?php

namespace App\Http;

use Illuminate\Http\Request;
use Symfony\Component\HttpFoundation\Response;

final class PublicJson
{
    public static function respond(Request $request, array $data): Response
    {
        $response = response()->json($data, options: JSON_UNESCAPED_UNICODE | JSON_UNESCAPED_SLASHES);
        $response->setPublic()->setMaxAge(0)->setEtag(hash('sha256', $response->getContent()));
        $response->headers->addCacheControlDirective('must-revalidate');
        $response->setVary('Accept-Language');
        $response->headers->set('Content-Language', app()->getLocale());
        $response->isNotModified($request);
        $request->attributes->set('publicCache', true);

        return $response;
    }
}
