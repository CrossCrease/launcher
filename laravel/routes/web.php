<?php

use App\Http\Controllers\MediaController;
use App\Livewire\Leaderboards;
use App\Livewire\Library;
use App\Livewire\Online;
use App\Livewire\Settings;
use App\Livewire\Stats;
use Illuminate\Support\Facades\Route;

Route::get('/', Library::class)->name('library');
Route::get('/online', Online::class)->name('online');
Route::get('/stats', Stats::class)->name('stats');
Route::get('/leaderboards', Leaderboards::class)->name('leaderboards');
Route::get('/settings', Settings::class)->name('settings');

Route::get('/media/cover/{id}', [MediaController::class, 'cover'])->name('cover');
Route::get('/media/profile/{id}/{file}', [MediaController::class, 'profileAsset'])->name('profile-asset');
Route::get('/media/brand/{file}', [MediaController::class, 'brand'])->name('brand');
