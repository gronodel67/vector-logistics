<?php

namespace App\Http\Controllers;

use App\Content\Catalogue;
use Illuminate\Http\Request;

final class PortalWeb
{
    private const MEDIA_TYPES = [
        'zip' => 'application/zip',
        'tar.gz' => 'application/gzip',
        'msi' => 'application/x-msi',
        'deb' => 'application/vnd.debian.binary-package',
        'rpm' => 'application/x-rpm',
        'appimage' => 'application/octet-stream',
        'dmg' => 'application/x-apple-diskimage',
        'apk' => 'application/vnd.android.package-archive',
        'ipa' => 'application/octet-stream',
        'xcarchive.zip' => 'application/zip',
    ];

    private const PLATFORMS = [
        'windows' => ['Windows', 'windows', ['msi', 'zip']],
        'linux' => ['Linux', 'linux', ['appimage', 'deb', 'rpm', 'tar.gz']],
        'android' => ['Android', 'android', ['apk']],
        'macos' => ['macOS', 'macos', ['dmg']],
        'ios' => ['iOS', 'ios', ['ipa', 'xcarchive.zip']],
    ];

    public function landing(Catalogue $catalogue, string $locale)
    {
        app()->setLocale($locale);
        $news = config('online.features.news')
            ? $catalogue->query('news', $locale, 'm4.1', null)->orderByDesc('p.published_at')
                ->orderByDesc('p.entry_id')->limit(3)->get()->map($catalogue->summary(...))
            : collect();

        return view('portal.home', compact('news'));
    }

    public function downloads(Request $request, string $locale)
    {
        app()->setLocale($locale);
        $explicit = $request->query('platform');
        $detected = $this->platformFromAgent($request->header('User-Agent', ''));
        $platform = is_string($explicit) && isset(self::PLATFORMS[$explicit]) ? $explicit : $detected;
        $platforms = self::PLATFORMS;
        $releases = $this->latestReleases();
        $current = $releases ? reset($releases) : null;
        $available = array_filter($releases, $this->available(...));

        return response()->view('portal.download', compact('platform', 'detected', 'platforms', 'available', 'current'))
            ->header('Vary', 'User-Agent')
            ->header('Cache-Control', 'private, no-store');
    }

    public function artifact(string $id)
    {
        $release = $this->latestReleases()[$id] ?? null;
        abort_unless($release && $this->available($release), 404);
        $file = $release['file'];

        return response('', 200, [
            'X-Accel-Redirect' => '/_release-files/'.$file,
            'Content-Type' => self::MEDIA_TYPES[$release['archive']],
            'Content-Disposition' => 'attachment; filename="'.$file.'"',
        ]);
    }

    private function platformFromAgent(string $agent): ?string
    {
        return match (true) {
            str_contains($agent, 'Android') => 'android',
            preg_match('/iPhone|iPad|iPod|Macintosh.*Mobile\//i', $agent) === 1 => 'ios',
            str_contains($agent, 'Windows NT') => 'windows',
            str_contains($agent, 'Macintosh') => 'macos',
            str_contains($agent, 'Linux') && ! str_contains($agent, 'CrOS') => 'linux',
            default => null,
        };
    }

    private function latestReleases(): array
    {
        $closed = config('portal.closed_test_downloads');
        $releases = array_filter(config('portal.releases'), fn (array $release) => $release['channel'] === 'release'
            || ($closed && $release['channel'] === 'closed-test'));
        if (! $releases) return [];
        uasort($releases, fn (array $left, array $right) => version_compare($right['version'], $left['version'])
            ?: strcmp($right['date'], $left['date'])
            ?: strcmp($right['publishedAt'] ?? '', $left['publishedAt'] ?? '')
            ?: strnatcmp($right['buildId'], $left['buildId']));
        $latest = reset($releases);
        $latestSet = $this->releaseSet($latest);

        return array_filter($releases, fn (array $release) => $release['version'] === $latest['version']
            && $this->releaseSet($release) === $latestSet);
    }

    private function releaseSet(array $release): string
    {
        return $release['channel'] === 'closed-test'
            ? ($release['releaseSet'] ?? $release['buildId'])
            : $release['buildId'];
    }

    private function available(array $release): bool
    {
        $directory = config('portal.download_root');
        if ($release['status'] !== 'approved' || ! $directory ||
            ($release['archive'] === 'xcarchive.zip' && $release['channel'] !== 'closed-test') ||
            ! in_array($release['archive'], self::PLATFORMS[$release['platform']][2] ?? [], true) ||
            ! preg_match('/^[a-zA-Z0-9][a-zA-Z0-9._-]+$/D', $release['file']) ||
            ! str_ends_with(strtolower($release['file']), '.'.$release['archive'])) {
            return false;
        }
        $path = $directory.'/'.$release['file'];

        return is_file($path) && ! is_link($path) && filesize($path) === $release['bytes'];
    }
}
