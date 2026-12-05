<?php

return [
    'limits' => ['topic' => 3, 'reply' => 10, 'reaction' => 30, 'vote' => 10, 'preview' => 12, 'report' => 10, 'poll' => 3, 'search' => 30],
    'support' => env('FORUM_SUPPORT_PATH', '/account/support'),
];
