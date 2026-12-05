<?php

namespace App\Cloud;

use App\Accounts\SocialPolicy;
use App\Content\Editorial;
use App\Http\ApiErrors;
use Carbon\CarbonImmutable;
use Illuminate\Support\Facades\DB;
use Illuminate\Support\Str;

final class CloudStore
{
    public const SLOT_LIMIT = 10;
    public const BYTE_LIMIT = 1024 * 1024 * 1024;

    public function __construct(private SocialPolicy $policy) {}

    public function own(int $user, string $id, bool $lock = false): ?object
    {
        $query = DB::table('cloud_slots')->where('id', $id)->where('user_id', $user);

        return ($lock ? $query->lockForUpdate() : $query)->first();
    }

    public function version(string $id, int $revision): ?object
    {
        return DB::table('cloud_versions')->where('slot_id', $id)->where('revision', $revision)->first();
    }

    public function usage(int $user): array
    {
        $slots = DB::table('cloud_slots')->where('user_id', $user);
        $bytes = DB::table('cloud_versions as v')->join('cloud_slots as s', 's.id', '=', 'v.slot_id')
            ->where('s.user_id', $user)->sum('v.bytes');

        return ['slots' => $slots->whereNull('deleted_at')->count(), 'slotLimit' => self::SLOT_LIMIT, 'bytes' => (int) $bytes, 'byteLimit' => self::BYTE_LIMIT];
    }

    public function reserve(int $user, int $bytes): string
    {
        return $this->policy->locked([$user], function () use ($user, $bytes) {
            DB::statement('SELECT pg_advisory_xact_lock(1876401)');
            DB::table('upload_reservations')->where('expires_at', '<=', now())->delete();
            if (DB::table('upload_reservations')->where('user_id', $user)->exists() || DB::table('upload_reservations')->count() >= 4) {
                throw new ApiErrors(429, 'cloud_upload_busy');
            }
            if ($this->usage($user)['bytes'] + $bytes > self::BYTE_LIMIT) {
                throw new ApiErrors(409, 'cloud_quota');
            }
            $id = (string) Str::uuid();
            DB::table('upload_reservations')->insert(['user_id' => $user, 'id' => $id, 'bytes' => $bytes, 'expires_at' => now()->addMinutes(10)]);

            return $id;
        });
    }

    public function release(string $reservation): void
    {
        DB::table('upload_reservations')->where('id', $reservation)->delete();
    }

    public function previous(int $user, string $op, string $key, string $fingerprint): ?array
    {
        $record = DB::table('cloud_operations')->where(['user_id' => $user, 'operation' => $op, 'key' => $key])
            ->where('expires_at', '>', now())->first();
        if (! $record) {
            return null;
        }
        if (! hash_equals($record->fingerprint, $fingerprint)) {
            throw new ApiErrors(409, 'idempotency_key_conflict');
        }

        return [(int) $record->status, json_decode($record->result, true, flags: JSON_THROW_ON_ERROR)];
    }

    public function install(int $user, string $id, string $key, string $fingerprint, string $reservation, string $tmp,
        int $length, string $sha, int $format, array $metadata, ?string $prior, bool $creation): array
    {
        return $this->policy->locked([$user], function () use ($user, $id, $key, $fingerprint, $reservation, $tmp,
            $length, $sha, $format, $metadata, $prior, $creation) {
            $op = 'PUT /cloud/slots/'.$id;
            $previous = $this->previous($user, $op, $key, $fingerprint);
            if ($previous) return $previous;
            $slot = $this->own($user, $id, true);
            $current = $slot ? $this->version($id, $slot->current_revision) : null;
            $this->precondition($current, $prior, $creation);
            if ($slot?->deleted_at) throw new ApiErrors(409, 'cloud_slot_deleted');
            if ($current && $current->sha256 === $sha) {
                $view = $this->view($current);
                $this->record($user, $op, $key, $fingerprint, 200, $view);
                return [200, $view];
            }
            $quota = $this->usage($user);
            if ((! $slot && $quota['slots'] >= self::SLOT_LIMIT) || $quota['bytes'] + $length > self::BYTE_LIMIT) {
                throw new ApiErrors(409, 'cloud_quota');
            }
            if (! $slot) {
                if (! DB::table('cloud_slots')->insertOrIgnore(['id' => $id, 'user_id' => $user, 'updated_at' => now()])) {
                    abort(404);
                }
            }

            $path = $this->path($reservation);
            if (! @rename($tmp, $path)) throw new ApiErrors(503, 'cloud_storage_unavailable');
            $version = $this->append($id, ($current->revision ?? 0) + 1, $reservation, $sha, $length, $format, $metadata, false);
            $status = $slot ? 200 : 201;
            $this->record($user, $op, $key, $fingerprint, $status, $version);

            return [$status, $version];
        });
    }

    public function change(int $user, string $id, string $etag, ?int $revision): array
    {
        return $this->policy->locked([$user], function () use ($user, $id, $etag, $revision) {
            $slot = $this->own($user, $id, true);
            abort_unless($slot, 404);
            $current = $this->version($id, $slot->current_revision);
            $this->precondition($current, $etag, false);
            if ($revision === null) {
                if ($slot->deleted_at) return $this->view($current);
                return $this->append($id, $current->revision + 1, null, null, 0, null,
                    json_decode($current->metadata, true, flags: JSON_THROW_ON_ERROR), true);
            }
            if ($slot->deleted_at && CarbonImmutable::parse($slot->deleted_at)->lt(now()->subDays(14))) {
                throw new ApiErrors(409, 'cloud_recovery_expired');
            }
            $source = $this->version($id, $revision);
            abort_unless($source?->object_path && is_file($this->path($source->object_path)), 404);
            $quota = $this->usage($user);
            if (($slot->deleted_at && $quota['slots'] >= self::SLOT_LIMIT) || $quota['bytes'] + $source->bytes > self::BYTE_LIMIT) {
                throw new ApiErrors(409, 'cloud_quota');
            }

            return $this->append($id, $current->revision + 1, $source->object_path, $source->sha256, $source->bytes, $source->format,
                json_decode($source->metadata, true, flags: JSON_THROW_ON_ERROR), false);
        });
    }

    private function record(int $user, string $op, string $key, string $fingerprint, int $status, array $data): void
    {
        DB::table('cloud_operations')->updateOrInsert(['user_id' => $user, 'operation' => $op, 'key' => $key],
            ['fingerprint' => $fingerprint, 'status' => $status, 'result' => Editorial::encode($data), 'expires_at' => now()->addDays(7)]);
    }

    private function append(string $slot, int $revision, ?string $object, ?string $sha, int $bytes, ?int $format, array $metadata, bool $deleted): array
    {
        $etag = '"r'.$revision.'-'.($sha ?? 'deleted').'"';
        DB::table('cloud_versions')->insert([
            'slot_id' => $slot, 'revision' => $revision, 'object_path' => $object,
            'sha256' => $sha, 'bytes' => $bytes, 'format' => $format,
            'metadata' => Editorial::encode($metadata), 'etag' => $etag, 'created_at' => now(),
        ]);
        DB::table('cloud_slots')->where('id', $slot)->update([
            'current_revision' => $revision, 'updated_at' => now(), 'deleted_at' => $deleted ? now() : null,
        ]);

        return $this->view($this->version($slot, $revision));
    }

    private function precondition(?object $current, ?string $prior, bool $creation): void
    {
        if (($creation && $current) || (! $creation && (! $current || $current->etag !== $prior))) {
            throw new ApiErrors(412, 'cloud_revision_conflict', $current ? ['current' => $this->view($current)] : []);
        }
    }

    public function view(object $row): array
    {
        return [
            'cloudSlotId' => $row->slot_id, 'revision' => (int) $row->revision, 'etag' => $row->etag,
            'format' => $row->format, 'bytes' => (int) $row->bytes, 'sha256' => $row->sha256,
            'deleted' => ! $row->object_path, 'metadata' => json_decode($row->metadata, true, flags: JSON_THROW_ON_ERROR),
            'createdAt' => CarbonImmutable::parse($row->created_at)->utc()->toIso8601ZuluString(),
        ];
    }

    public function directory(): string
    {
        $root = config('online.private_root').'/cloud';
        if (! is_dir($root) && ! @mkdir($root, 0700, true) && ! is_dir($root)) throw new ApiErrors(503, 'cloud_storage_unavailable');

        return $root;
    }

    public function path(string $id): string
    {
        if (! Str::isUuid($id)) throw new ApiErrors(503, 'cloud_storage_unavailable');

        return $this->directory().'/'.$id;
    }
}
