<?php

return [
    'download_root' => env('PORTAL_DOWNLOAD_ROOT'),
    'closed_test_downloads' => env('PORTAL_ALLOW_CLOSED_TEST_BUILDS', false),
    'releases' => json_decode(file_get_contents(__DIR__.'/portal-releases.json'), true, flags: JSON_THROW_ON_ERROR),
];
