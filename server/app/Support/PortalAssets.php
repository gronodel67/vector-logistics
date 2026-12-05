<?php

namespace App\Support;

final class PortalAssets
{
    public static function url(string $entry): string
    {
        static $manifest;
        $manifest ??= json_decode(file_get_contents(public_path('portal/manifest.json')), true, flags: JSON_THROW_ON_ERROR);

        return '/portal/'.$manifest[$entry];
    }
}
