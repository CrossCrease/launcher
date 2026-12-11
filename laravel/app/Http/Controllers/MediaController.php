<?php

namespace App\Http\Controllers;

use App\Support\Library;
use Illuminate\Http\Response;
use Symfony\Component\HttpFoundation\BinaryFileResponse;

/** Covers and brand images. Only the files named here are ever served. */
class MediaController
{
    /** The desktop launcher's cover for a game, or a drawn one in the game's colour. */
    public function cover(string $id): BinaryFileResponse|Response
    {
        $file = Library::coverFile($id);
        if ($file) return response()->file($file, ['Cache-Control' => 'private, max-age=300']);
        $game = Library::game($id);
        abort_unless($game, 404);
        $svg = view('partials.cover-svg', ['game' => $game])->render();
        return response($svg, 200, ['Content-Type' => 'image/svg+xml', 'Cache-Control' => 'private, max-age=300']);
    }

    /** A profile's own image (cover badge, partner logo). */
    public function profileAsset(string $id, string $file): BinaryFileResponse
    {
        abort_unless(preg_match('/^[a-z0-9_-]{1,40}$/', $id) && preg_match('/^[A-Za-z0-9._-]+\.png$/', $file), 404);
        $path = config('crosscrease.profiles').DIRECTORY_SEPARATOR.$id.DIRECTORY_SEPARATOR.$file;
        abort_unless(is_file($path), 404);
        return response()->file($path, ['Cache-Control' => 'private, max-age=3600']);
    }

    /** The CrossCrease logo, wordmark and icon from the launcher repository. */
    public function brand(string $file): BinaryFileResponse
    {
        abort_unless(in_array($file, ['crosscrease-cc-logo.png', 'crosscrease-wordmark.png', 'crosscrease.ico'], true), 404);
        $path = config('crosscrease.assets').DIRECTORY_SEPARATOR.$file;
        abort_unless(is_file($path), 404);
        return response()->file($path, ['Cache-Control' => 'private, max-age=86400']);
    }
}
