<?php

namespace App\Cloud;

use App\Http\ApiErrors;

final class SaveEnvelope
{
    public const HEADER = 48;
    public const MAX_REQUEST = 131 * 1024 * 1024;

    private const LIMITS_MIB = [3 => 24, 4 => 24, 5 => 24, 6 => 24, 7 => 64, 8 => 64, 9 => 130];

    public static function receive($source, ?string $temporary, int $length, string $claimedHash): int
    {
        $header = stream_get_contents($source, self::HEADER);
        if (! is_string($header) || strlen($header) !== self::HEADER || substr($header, 0, 8) !== 'VLM0SAVE') {
            throw new ApiErrors(422, 'save_header_invalid');
        }
        ['format' => $format, 'bytes' => $bytes] = unpack('Vformat/Vbytes', $header, 8);
        if (! isset(self::LIMITS_MIB[$format])) {
            throw new ApiErrors(422, 'save_format_unsupported');
        }
        if ($bytes <= 0 || $bytes !== $length - self::HEADER || $bytes > self::LIMITS_MIB[$format] * 1024 * 1024) {
            throw new ApiErrors(422, 'save_length_invalid');
        }
        $file = $temporary === null ? null : @fopen($temporary, 'xb');
        if ($file === false) {
            throw new ApiErrors(503, 'cloud_storage_unavailable');
        }
        try {
            $outer = hash_init('sha256');
            $inner = hash_init('sha256');
            if ($file !== null) {
                if (! @chmod($temporary, 0600)) throw new ApiErrors(503, 'cloud_storage_unavailable');
                self::write($file, $header);
            }
            hash_update($outer, $header);
            for ($remaining = $bytes; $remaining > 0; $remaining -= strlen($chunk)) {
                $chunk = fread($source, min($remaining, 65536));
                if ($chunk === false || $chunk === '') {
                    throw new ApiErrors(422, 'save_length_invalid');
                }
                hash_update($inner, $chunk);
                hash_update($outer, $chunk);
                if ($file !== null) self::write($file, $chunk);
            }
            if (fread($source, 1) !== '' || ! hash_equals(substr($header, 16, 32), hash_final($inner, true)) ||
                ! hash_equals($claimedHash, hash_final($outer))) {
                throw new ApiErrors(422, 'save_checksum_mismatch');
            }
            if ($file !== null && (! @fflush($file) || ! @fsync($file))) {
                throw new ApiErrors(503, 'cloud_storage_unavailable');
            }
        } finally {
            if ($file !== null) fclose($file);
        }

        return $format;
    }

    private static function write($stream, string $value): void
    {
        if (@fwrite($stream, $value) !== strlen($value)) {
            throw new ApiErrors(503, 'cloud_storage_unavailable');
        }
    }
}
