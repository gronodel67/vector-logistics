<?php

namespace Tests;

use App\Accounts\SecurityTokens;
use App\Models\User;
use Illuminate\Foundation\Testing\TestCase as BaseTestCase;
use Illuminate\Support\Facades\Artisan;
use Illuminate\Support\Facades\Mail;
use Illuminate\Testing\TestResponse;
use Symfony\Component\Mime\Email;
use Symfony\Component\Process\Process;

abstract class TestCase extends BaseTestCase
{
    private static array $openApiResponses = [];

    protected function setUp(): void
    {
        parent::setUp();
        $this->withHeaders(['Accept-Language' => 'ru']);
        $connection = config('database.default');
        $database = config("database.connections.$connection.database");
        if ($connection !== 'pgsql' || ! is_string($database) || ! str_ends_with($database, '_test') ||
            config("database.connections.$connection.url")) {
            throw new \RuntimeException('Изолированная база PostgreSQL с суффиксом _test обязательна.');
        }
        Artisan::call('migrate:fresh', ['--force' => true]);
        config(['mail.from.address' => 'sender@example.test']);
    }

    protected function systemMail(string $subject, ?string $recipient = null): Email
    {
        Artisan::call('queue:work', ['--queue' => 'system', '--stop-when-empty' => true, '--sleep' => 0]);
        $mail = Mail::getSymfonyTransport()->messages()->reverse()->map(fn ($sent) => $sent->getOriginalMessage())
            ->first(fn (Email $message) => $message->getSubject() === $subject &&
                ($recipient === null || $message->getTo()[0]->getAddress() === $recipient));
        $this->assertNotNull($mail, 'Expected system mail: '.$subject);
        return $mail;
    }

    protected function finishWebLogin(string $email, string $locale = 'ru', ?string $factor = null): TestResponse
    {
        $message = $this->systemMail($locale === 'en' ? 'Your sign-in code' : 'Код подтверждения входа', $email);
        $this->assertSame(1, preg_match('/^([0-9]{6})$/m', $message->getTextBody(), $found));
        return $this->post('/account/login/code', ['code' => $found[1], 'factor' => $factor]);
    }

    protected function gameCode(User $user): string
    {
        return 'vl-game-'.SecurityTokens::issue($user->refresh(), 'game_login', 10)[1];
    }

    public function call($method, $uri, $parameters = [], $cookies = [], $files = [], $server = [], $content = null)
    {
        $response = parent::call($method, $uri, $parameters, $cookies, $files, $server, $content);
        $session = $response->getCookie(config('session.cookie'), decrypt: false);
        if ($session !== null) {
            $this->withUnencryptedCookie($session->getName(), $session->getValue());
        }
        $report = getenv('VL_OPENAPI_REPORT');
        $route = request()->route();
        if (! $report || ! $route || ! str_starts_with($route->uri(), 'api/v1/')) {
            return $response;
        }

        if (self::$openApiResponses === []) {
            $tool = base_path('contract/check.py');
            register_shutdown_function(static function () use ($tool, $report): void {
                $validator = new Process([getenv('VL_PYTHON') ?: 'python', $tool, '--audit-report', $report], timeout: 45);
                $validator->setInput(implode("\n", self::$openApiResponses));
                $validator->run();
                if (! $validator->isSuccessful()) {
                    fwrite(STDERR, $validator->getErrorOutput());
                    exit(1);
                }
            });
        }
        $media = explode(';', $response->headers->get('Content-Type', ''))[0];
        self::$openApiResponses[] = json_encode([
            'method' => strtolower($method), 'path' => substr($route->uri(), strlen('api/v1')),
            'status' => $response->getStatusCode(), 'type' => $media,
            'body' => $media === 'application/json' ? $response->getContent() : null,
        ], JSON_THROW_ON_ERROR);

        return $response;
    }
}
