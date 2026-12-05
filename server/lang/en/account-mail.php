<?php

return [
    'brand' => 'Vector Logistics',
    'fallback' => 'If the button does not work, copy this link into your browser.',
    'verify' => [
        'subject' => 'Confirm your email',
        'title' => 'Confirm your email',
        'intro' => 'Verify your address to finish setting up your account and use the simulator’s online features.',
        'action' => 'Confirm email',
        'expires' => 'This link is valid for 24 hours from the time of your request.',
        'ignore' => 'If you did not create an account, you can ignore this email.',
    ],
    'reset' => [
        'subject' => 'Reset your password',
        'title' => 'Reset your password',
        'intro' => 'You requested a password reset. Open the link to choose a new password for your account.',
        'action' => 'Set a new password',
        'expires' => 'This link is valid for 30 minutes from the time of your request.',
        'ignore' => 'If you did not request a reset, you can ignore this email. Your password will stay the same.',
    ],
];
