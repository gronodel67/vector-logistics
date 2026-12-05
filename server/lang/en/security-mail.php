<?php

return [
    'fields' => [
        'time' => 'Sign-in time',
        'device' => 'Device',
        'os' => 'Operating system',
        'location' => 'Approximate location',
        'reason' => 'Support decision',
    ],
    'login_code' => [
        'title' => 'Your sign-in code',
        'intro' => 'Enter the code on the sign-in page. The code is valid for 10 minutes.',
    ],
    'game_login_code' => [
        'title' => 'Your game sign-in code',
        'intro' => 'Enter this one-time code in the game’s password field. The code is valid for 10 minutes.',
    ],
    'new_login' => [
        'title' => 'New sign-in to your account',
        'intro' => 'If you do not recognize this sign-in, end your sessions on all devices. The link is valid for 24 hours.',
        'action' => 'End all sessions',
    ],
    'backup_code' => [
        'title' => 'Verify your backup email',
        'intro' => 'Enter the code in your security settings. The code is valid for 10 minutes.',
    ],
    'backup_changed' => [
        'title' => 'Backup email changed',
        'intro' => 'Your backup email settings have changed. Check your account settings if you do not recognize this change.',
    ],
    'backup_reset' => [
        'title' => 'Reset your password using backup email',
        'intro' => 'Choose a new password within 30 minutes. To sign in, enter your primary email address and choose to send the code to your backup email.',
        'action' => 'Choose a new password',
    ],
    'support_verify' => [
        'title' => 'Verify your recovery contact',
        'intro' => 'Confirm the email address within 30 minutes to submit your request to support.',
        'action' => 'Confirm email',
    ],
    'support_open' => [
        'title' => 'Recovery request received',
        'intro' => 'A moderator will review your request. You can check its status using the link.',
        'action' => 'Open request',
    ],
    'support_inbox' => [
        'title' => 'New account recovery request',
        'intro' => 'The requester has verified their contact email.',
        'action' => 'Open request',
    ],
    'support_approved' => [
        'title' => 'Account recovery approved',
        'intro' => 'This address is now your primary account email. Set a new password using the link within 24 hours.',
        'action' => 'Recover account',
    ],
    'support_denied' => [
        'title' => 'Recovery request denied',
        'intro' => 'A moderator completed the review. You can check the status and leave feedback.',
    ],
    'support_closed' => [
        'title' => 'Recovery request closed',
        'intro' => 'You closed the request. You can still leave feedback for support.',
        'action' => 'Open request',
    ],
    'support_feedback' => [
        'title' => 'Support feedback received',
        'intro' => 'Thank you. Your rating was saved with your request.',
        'action' => 'Open request',
    ],
    'support_security_notice' => [
        'title' => 'Your account was recovered by support',
        'intro' => 'A moderator approved recovery. The previous password, second factor and active sessions were revoked.',
    ],
];
