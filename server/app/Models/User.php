<?php

namespace App\Models;

use Illuminate\Foundation\Auth\User as Authenticatable;
use Illuminate\Notifications\Notifiable;
use Laravel\Sanctum\HasApiTokens;

final class User extends Authenticatable
{
    use HasApiTokens, Notifiable;

    protected $fillable = ['name', 'email', 'password'];

    protected $hidden = ['password', 'remember_token', 'totp_secret', 'totp_counter', 'session_epoch', 'recovery_email'];

    protected function casts(): array
    {
        return [
            'email_verified_at' => 'datetime',
            'closed_at' => 'datetime',
            'totp_secret' => 'encrypted',
            'password' => 'hashed',
        ];
    }
}
