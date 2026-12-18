define(['connectionManager'], function(connectionManager) {
    'use strict';

    function Controller(page) {
        var api = connectionManager.currentApiClient(),
            state = {
                shows: [],
                showTotal: 0,
                showQueryKey: '',
                showLoading: false,
                discoverGeneration: 0,
                showLoadGeneration: 0,
                data: null,
                availability: null,
                columnCount: 1,
                paneCount: 1,
                cells: {},
                selectedColumn: 0,
                searchSuggesting: false,
                searchDirty: false,
                refreshToken: Date.now(),
                syncing: false,
                scrollSource: null,
                scrollRatio: 0,
                scrollFrame: 0,
                syncTimer: 0,
                loadGeneration: 0
            };
        page.addEventListener('viewhide', function() {
            page.classList.remove('ctsi-ctrl-down');
        });
        page.addEventListener('error', function(e) {
            var image = e.target;
            if (image && image.matches && image.matches('.ctsi-show-preview img')) image.closest('.ctsi-show-preview-image').classList.add('missing');
        }, true);
        document.addEventListener('keydown', function(e) {
            if ((e.key === 'Control' || e.ctrlKey) && page.offsetParent !== null) page.classList.add('ctsi-ctrl-down');
        });
        document.addEventListener('keyup', function(e) {
            if (e.key === 'Control' || !e.ctrlKey) page.classList.remove('ctsi-ctrl-down');
        });
        window.addEventListener('blur', function() {
            page.classList.remove('ctsi-ctrl-down');
        });

        function url(path, args) {
            return api.getUrl('ProviderImageHelper/' + path, args || {});
        }

        function request(path, args) {
            return api.getJSON(url(path, args));
        }

        function post(path, body) {
            return api.ajax({
                type: 'POST',
                url: url(path),
                data: JSON.stringify(body),
                contentType: 'application/json'
            });
        }

        function del(path, args) {
            return api.ajax({
                type: 'DELETE',
                url: url(path, args),
                dataType: 'json'
            });
        }

        function setLoading(active, message) {
            page.classList.toggle('ctsi-loading', active);
            page.querySelector('#ctsiStatus').textContent = message || '';
        }

        function esc(s) {
            return String(s || '').replace(/[&<>"']/g, function(c) {
                return {
                    '&': '&amp;',
                    '<': '&lt;',
                    '>': '&gt;',
                    '"': '&quot;',
                    "'": '&#39;'
                } [c];
            });
        }

        function toast(s) {
            var e = document.createElement('div');
            e.className = 'ctsi-toast';
            e.textContent = s;
            document.body.appendChild(e);
            setTimeout(function() {
                e.remove();
            }, 3000);
        }

        function key(seasonId, type) {
            return seasonId + '|' + type;
        }

        function cellKey(k, col) {
            return k + '|' + col;
        }

        function sourceLabel(provider) {
            var p = String(provider || 'Unknown').toLowerCase();
            if (p.indexOf('moviedb') >= 0 || p.indexOf('movie database') >= 0 || p === 'tmdb') return 'TheMovieDb · Season';
            if (p.indexOf('tvdb') >= 0 && p.indexOf('series') >= 0) return 'TheTVDB · Series';
            if (p.indexOf('tvdb') >= 0) return 'TheTVDB · Season';
            if (p.indexOf('fanart') >= 0) return 'FanArt';
            return provider || 'Unknown';
        }

        function secure(v) {
            return String(v || '').replace(/^http:/i, 'https:');
        }

        function setSelection(select, values) {
            select._totalRecordCount = null;
            select.setValues(values, false);
        }

        function csvValues(select, csv) {
            var values = String(csv || '').split(',');
            return Array.prototype.map.call(select.options, function(option) {
                    return option.value;
                })
                .filter(function(value) {
                    return values.indexOf(value) >= 0;
                });
        }

        function settingValue(result, name, fallback) {
            var response = result;
            if (typeof response === 'string') try {
                response = JSON.parse(response);
            } catch (ignore) {
                return fallback;
            }
            if (!response) return fallback;
            var lower = name.charAt(0).toLowerCase() + name.slice(1);
            if (response[name] !== undefined && response[name] !== null) return response[name];
            if (response[lower] !== undefined && response[lower] !== null) return response[lower];
            return fallback;
        }
        var layoutPreferences = {
            season: 'poster,banner',
            series: 'poster,thumb,banner,backdrop'
        };
        var layoutTypes = {
            season: ['poster', 'banner'],
            series: ['poster', 'thumb', 'banner', 'backdrop']
        };
        var layoutNames = {
            poster: 'Poster',
            thumb: 'Thumb',
            banner: 'Banner',
            backdrop: 'Backdrop'
        };

        function currentLevel() {
            return page.querySelector('#ctsiLevel').value;
        }

        function layoutSelect() {
            return page.querySelector('#ctsiLayout');
        }

        function selectedLayouts() {
            var allowed = layoutTypes[currentLevel()],
                values = (layoutSelect().getValues() || []).filter(function(value) {
                    return allowed.indexOf(value) >= 0;
                });
            return values.length ? allowed.filter(function(value) {
                return values.indexOf(value) >= 0;
            }) : allowed.slice();
        }

        function layoutValue() {
            return selectedLayouts().join(',');
        }

        function applyLayoutPreference(level) {
            var select = layoutSelect(),
                allowed = layoutTypes[level];
            select.innerHTML = allowed.map(function(value) {
                return '<option value="' + value + '">' + layoutNames[value] + '</option>';
            }).join('');
            var values = csvValues(select, layoutPreferences[level]);
            if (!values.length) values = allowed.slice();
            layoutPreferences[level] = values.join(',');
            setSelection(select, values.length === allowed.length ? [] : values);
        }

        function includeAllLanguages() {
            return page.querySelector('#ctsiOptions').getValues().indexOf('languages') >= 0;
        }

        function currentShowQueryKey(ignoreSearch) {
            return page.querySelector('#ctsiLevel').value + '|' + page.querySelector('#ctsiFilter').value + '|' + layoutValue() + '|' + (ignoreSearch ? '' : page.querySelector('#ctsiSearch').value);
        }

        function refreshFilterCounts() {
            var level = page.querySelector('#ctsiLevel').value,
                filters = level === 'series' ? ['ignored', 'show-missingposter', 'show-missingbanner', 'show-missingthumb', 'show-missingbackdrop'] : ['ignored', 'season-missingposter', 'season-missingposterspecial', 'season-missingbanner', 'season-missingbannerspecial'];
            return Promise.all(filters.map(function(name) {
                return request('Discover', {
                    Level: level,
                    Filter: name,
                    Search: '',
                    StartIndex: 0,
                    Limit: 1
                }).then(function(x) {
                    if (level !== page.querySelector('#ctsiLevel').value) return;
                    var option = page.querySelector('#ctsiFilter option[value="' + name + '"]');
                    if (option) {
                        var labels = {
                            ignored: 'Ignored',
                            'show-missingposter': 'Missing Show Poster',
                            'season-missingposter': 'Missing Season Poster',
                            'season-missingposterspecial': 'Missing Season Poster (S)',
                            'show-missingbanner': 'Missing Show Banner',
                            'season-missingbanner': 'Missing Season Banner',
                            'season-missingbannerspecial': 'Missing Season Banner (S)',
                            'show-missingthumb': 'Missing Show Thumb',
                            'show-missingbackdrop': 'Missing Show Backdrop'
                        };
                        option.textContent = (labels[name] || name) + ' (' + Number(x.TotalRecordCount || 0) + ')';
                    }
                });
            }));
        }

        function showSearchResults(preserveScroll) {
            var results = page.querySelector('#ctsiShows'),
                scrollTop = preserveScroll ? results.scrollTop : 0,
                open = state.searchSuggesting && (state.shows.length > 0 || state.showLoading),
                footer = state.showLoading ? 'Loading shows…' : state.shows.length < state.showTotal ? 'Scroll for more · ' + state.shows.length + ' of ' + state.showTotal : 'Showing ' + state.shows.length + ' of ' + state.showTotal;
            results.innerHTML = state.shows.map(function(s) {
                return '<button type="button" role="option" class="ctsi-search-result" data-id="' + esc(s.Id) + '" data-name="' + esc(s.Name) + '">' + esc(s.Name) + '</button>';
            }).join('') + (open ? '<div class="ctsi-search-progress">' + esc(footer) + '</div>' : '');
            results.hidden = !open;
            if (preserveScroll) results.scrollTop = scrollTop;
            var handle = page.querySelector('#ctsiSearchHandle');
            if (handle) handle.setAttribute('aria-expanded', open ? 'true' : 'false');
        }

        function discover(reset, ignoreSearch) {
            var queryKey = currentShowQueryKey(ignoreSearch);
            if (!reset && state.showLoading) return Promise.resolve();
            if (reset) {
                state.discoverGeneration++;
                state.shows = [];
                state.showTotal = 0;
                state.showQueryKey = queryKey;
            }
            var generation = state.discoverGeneration,
                start = state.shows.length,
                searchValue = ignoreSearch ? '' : page.querySelector('#ctsiSearch').value;
            state.showLoading = true;
            showSearchResults(!reset);
            return request('Discover', {
                Level: page.querySelector('#ctsiLevel').value,
                Filter: page.querySelector('#ctsiFilter').value,
                AvailableType: layoutValue(),
                IncludeAllLanguages: includeAllLanguages(),
                Search: searchValue,
                StartIndex: start,
                Limit: 50
            }).then(function(x) {
                if (generation !== state.discoverGeneration) return;
                var items = x.Items || [];
                state.shows = reset ? items : state.shows.concat(items);
                state.showTotal = Number(x.TotalRecordCount || 0);
                state.showLoading = false;
                showSearchResults(!reset);
            }).catch(function(e) {
                if (generation === state.discoverGeneration) {
                    state.showLoading = false;
                    showSearchResults(!reset);
                }
                throw e;
            });
        }

        function currentCandidate(season, type) {
            var exists = type === 'Poster' ? season.CurrentPoster : season.CurrentBanner,
                itemId = type === 'Poster' ? season.CurrentPosterItemId : season.CurrentBannerItemId,
                imageTag = type === 'Poster' ? season.CurrentPosterTag : season.CurrentBannerTag;
            return exists ? {
                Current: true,
                SeasonId: season.Id,
                ImageItemId: itemId,
                Width: type === 'Poster' ? season.CurrentPosterWidth : season.CurrentBannerWidth,
                Height: type === 'Poster' ? season.CurrentPosterHeight : season.CurrentBannerHeight,
                ImageTag: imageTag,
                Type: type,
                Provider: 'Current'
            } : null;
        }

        function candidateImage(candidate) {
            if (candidate.Current) {
                var imageUrl = api.getImageUrl(candidate.ImageItemId, {
                    type: candidate.Type === 'Poster' ? 'Primary' : 'Banner',
                    tag: candidate.ImageTag,
                    quality: 90
                });
                return imageUrl + (imageUrl.indexOf('?') >= 0 ? '&' : '?') + 'ctsi=' + state.refreshToken;
            }
            return secure(candidate.ThumbnailUrl || candidate.Url);
        }

        function candidatePosition(candidate, k) {
            if (!candidate || candidate.Current) return 0;
            var bits = k.split('|'),
                season = state.data.Seasons.find(function(item) {
                    return item.Id === bits[0];
                }),
                matches = season ? matchingProviderImages(season, bits[1], candidate.Provider) : [],
                position = 0;
            matches.some(function(match, index) {
                if (match === candidate || match.Url === candidate.Url) {
                    position = index + 1;
                    return true;
                }
                return false;
            });
            return position;
        }

        function hasSize(candidate) {
            return !!(candidate.Width && candidate.Height);
        }

        function imageLabel(candidate, index) {
            var name = candidate.Current ? 'Emby' + (candidate.Type === 'Backdrop' ? ' ' + (index + 1) : '') : providerShort(candidate.Provider),
                size = hasSize(candidate) ? candidate.Width + '×' + candidate.Height : candidate.Current ? '' : '?×?';
            return size ? name + ' · ' + size : name;
        }

        // Emby has not always probed a current image's size, so without one the label is completed from the loaded image (see watchImageSize).
        function labelMarkup(candidate, index) {
            var label = imageLabel(candidate, index),
                unsized = candidate.Current && !hasSize(candidate);
            return '<div class="ctsi-meta"><span class="ctsi-meta-text' + (candidate.Current ? '' : ' provider-' + providerKey(candidate.Provider)) + '"' + (unsized ? ' data-size-label="' + esc(label) + '"' : '') + '>' + esc(label) + '</span></div>';
        }

        function applyButton() {
            return '<button type="button" class="ctsi-icon ctsi-now" title="Apply this image now" aria-label="Apply this image">✓</button>';
        }

        // bulk: Ctrl turns this action into one that affects more than this image, and the button says so.
        function removeButton(title, attrs, bulk) {
            return '<button type="button" class="ctsi-icon ctsi-remove-current' + (bulk ? ' ctsi-bulk' : '') + '"' + (attrs || '') + ' title="' + esc(title) + '" aria-label="Remove this image">×</button>';
        }

        function watchImageSize(card) {
            var img = card.querySelector('img'),
                label = card.querySelector('.ctsi-meta-text[data-size-label]');
            if (!label) return;
            var show = function() {
                if (img.naturalWidth) label.textContent = label.dataset.sizeLabel + ' · ' + img.naturalWidth + '×' + img.naturalHeight;
            };
            img.onload = show;
            if (img.complete) show();
        }

        function candidateCard(candidate, context, k, col) {
            var current = !!candidate.Current,
                src = candidateImage(candidate),
                position = candidatePosition(candidate, k) || '?',
                actions = current ? removeButton('Remove this image from Emby; hold Ctrl to remove this type from all seasons', '', true) : applyButton(),
                clear = context === 'compare' ? '<button type="button" class="ctsi-icon ctsi-clear ctsi-bulk" title="Clear this candidate; hold Ctrl to clear this type and column for all seasons" aria-label="Clear this candidate">×</button>' : '';
            return '<div class="ctsi-card ' + candidate.Type.toLowerCase() + (current ? ' current' : '') + '" draggable="true" data-origin="' + context + '" data-key="' + k + '" data-col="' + col + '" data-url="' + esc(candidate.Url || '') + '" data-image-tag="' + esc(candidate.ImageTag || '') + '"><img draggable="false" loading="lazy" referrerpolicy="no-referrer" src="' + esc(src) + '" data-fallback="' + esc(current ? '' : secure(candidate.Url)) + '">' + (current ? '' : '<span class="ctsi-provider-position provider-' + providerKey(candidate.Provider) + '">' + position + '</span>') + labelMarkup(candidate) + actions + clear + '</div>';
        }

        function diagnosticGhosts(season, type) {
            var countName = type === 'Poster' ? 'PosterCount' : 'BannerCount',
                supportName = type === 'Poster' ? 'SupportsPosters' : 'SupportsBanners';
            return (season.ProviderDiagnostics || []).filter(function(d) {
                return d[supportName] && (d.Status === 'Pending' || Number(d[countName] || 0) === 0 || d.UsedStaleCache);
            }).map(function(d) {
                var pending = d.Status === 'Pending',
                    failure = ['Success', 'Cached', 'Empty', 'Pending'].indexOf(d.Status) < 0,
                    message = d.Message || (d.Status === 'Empty' ? 'Provider returned no ' + type.toLowerCase() + ' images.' : 'Provider response unavailable.'),
                    retry = d.RetryAfterSeconds ? ' Retry in about ' + d.RetryAfterSeconds + 's.' : '',
                    provider = sourceLabel(d.Provider),
                    heading = pending ? 'Fetching ' + (provider.indexOf('MovieDb') >= 0 ? 'TMDB' : provider.indexOf('TVDB') >= 0 ? 'TVDB' : provider) : provider;
                return '<div class="ctsi-provider-ghost ' + type.toLowerCase() + ' ' + (pending ? 'pending' : failure ? 'warning' : 'empty') + '"><strong>' + esc(heading) + '</strong><span>' + esc(message + retry) + '</span>' + (failure ? '<button type="button" class="ctsi-provider-retry">Retry</button>' : '') + '</div>';
            }).join('');
        }

        function markProvidersPending() {
            if (!state.data) return;
            (state.data.Seasons || []).forEach(function(s) {
                (s.ProviderDiagnostics || []).forEach(function(d) {
                    d.Status = 'Pending';
                    d.Message = 'Provider response pending…';
                    d.PosterCount = 0;
                    d.BannerCount = 0;
                    d.UsedStaleCache = false;
                });
            });
            render();
        }

        function providerWarnings(data) {
            var failures = [];
            (data.Seasons || []).forEach(function(s) {
                (s.ProviderDiagnostics || []).forEach(function(d) {
                    if (['Success', 'Cached', 'Empty'].indexOf(d.Status) < 0) failures.push({
                        season: s.Name,
                        provider: sourceLabel(d.Provider),
                        message: d.Message
                    });
                });
            });
            if (!failures.length) return '';
            var providers = [];
            failures.forEach(function(f) {
                if (providers.indexOf(f.provider) < 0) providers.push(f.provider);
            });
            return 'Some images may be missing: ' + providers.join(', ') + ' reported problems for ' + failures.length + ' season/provider request' + (failures.length === 1 ? '' : 's') + '. Correlation ' + (data.CorrelationId || 'unavailable') + '.';
        }

        function slot(content, classes, attrs) {
            return '<div class="ctsi-slot-wrap ' + (classes || '') + '"><div class="ctsi-slot" ' + (attrs || '') + '>' + content + '</div></div>';
        }

        function lane(season, type, images) {
            var k = key(season.Id, type),
                current = currentCandidate(season, type),
                html = '<div class="ctsi-slot-wrap ctsi-current"><div class="ctsi-slot" data-key="' + k + '" data-col="-1" data-type="' + type + '">' + (current ? candidateCard(current, 'current', k, -1) : '<span>None</span>') + '</div><button type="button" class="ctsi-next-missing" data-type="' + type + '">Next missing</button></div>';
            for (var col = 0; col < state.columnCount; col++) {
                var candidate = state.cells[cellKey(k, col)];
                html += slot(candidate ? candidateCard(candidate, 'compare', k, col) : '<span>Drop candidate</span>', 'ctsi-compare ' + (state.selectedColumn === col ? 'ctsi-column-selected' : ''), 'data-key="' + k + '" data-col="' + col + '" data-type="' + type + '"');
            }
            html += slot('<span class="ctsi-plus-circle">＋</span>', 'ctsi-new', 'data-key="' + k + '" data-col="' + state.columnCount + '" data-type="' + type + '" title="Add comparison column"');
            return '<div class="ctsi-lane ' + type.toLowerCase() + '"><div class="ctsi-workspace">' + html + '</div><div class="ctsi-pool" data-key="' + esc(k) + '" title="Shift+mouse-wheel also scrolls horizontally&#10;Ctrl-drag applies this image position for all seasons"><div class="ctsi-strip ' + type.toLowerCase() + '">' + images.map(function(i) {
                return candidateCard(i, 'pool', k, -2);
            }).join('') + diagnosticGhosts(season, type) + '</div></div></div>';
        }

        function compareHeader(showApply) {
            var columns = '';
            for (var i = 0; i < state.columnCount; i++) columns += '<div class="ctsi-header-column ' + (state.selectedColumn === i ? 'selected' : '') + '"><button class="ctsi-header-select" data-col="' + i + '" title="Select this comparison column" aria-label="Select comparison column ' + (i + 1) + '">' + (state.selectedColumn === i ? '✓' : '') + '</button>' + (showApply && state.selectedColumn === i ? '<button is="emby-button" class="raised ctsi-apply-all" title="All populated cells in this column will be applied to Emby">Apply All</button>' : '') + (state.columnCount > 1 ? '<button class="ctsi-header-remove" data-col="' + i + '" title="Remove this comparison column">×</button>' : '') + '</div>';
            return '<div class="ctsi-compare-heading"><div class="ctsi-heading-row"><div class="ctsi-heading-current"></div>' + columns + '<div class="ctsi-heading-add"></div></div></div>';
        }

        function seasonMarkup(s, index, paneIndex, layout, globalIndex) {
            var paneControls = index === 0 && paneIndex === 0 ? '<div class="ctsi-pane-controls" title="Split seasons into more panes"><span class="ctsi-pane-count">' + state.paneCount + ' pane' + (state.paneCount === 1 ? '' : 's') + '</span><button class="ctsi-pane-less" type="button" title="Use fewer panes" ' + (state.paneCount === 1 ? 'disabled' : '') + '>−</button><button class="ctsi-pane-more" type="button" title="Use more panes" ' + (state.paneCount >= state.data.Seasons.length ? 'disabled' : '') + '>＋</button></div>' : '';
            return '<section class="ctsi-season" data-season-index="' + globalIndex + '" data-local-index="' + index + '" data-pane-index="' + paneIndex + '"><div class="ctsi-season-title-row"><h3>' + esc(s.Name) + '</h3>' + (index === 0 ? compareHeader(paneIndex === 0) : '') + paneControls + '</div>' + (layout.indexOf('poster') >= 0 ? lane(s, 'Poster', s.Posters) : '') + (layout.indexOf('banner') >= 0 ? lane(s, 'Banner', s.Banners) : '') + '</section>';
        }

        function showImage(type) {
            var imageUrl = api.getImageUrl(state.data.SeriesId, {
                type: type,
                quality: 90
            });
            return imageUrl + (imageUrl.indexOf('?') >= 0 ? '&' : '?') + 'ctsi=' + state.refreshToken;
        }

        function showPreview() {
            return '<span class="ctsi-show-preview" aria-hidden="true"><span class="ctsi-show-preview-image poster"><img draggable="false" alt="" src="' + esc(showImage('Primary')) + '"><span>Poster unavailable</span></span><span class="ctsi-show-preview-image banner"><img draggable="false" alt="" src="' + esc(showImage('Banner')) + '"><span>Banner unavailable</span></span></span>';
        }

        function poolScrollPositions(root) {
            var positions = {};
            root.querySelectorAll('.ctsi-pool[data-key]').forEach(function(pool) {
                positions[pool.dataset.key] = pool.scrollLeft;
            });
            return positions;
        }

        function restorePoolScrollPositions(root, positions) {
            root.querySelectorAll('.ctsi-pool[data-key]').forEach(function(pool) {
                if (Object.prototype.hasOwnProperty.call(positions, pool.dataset.key)) pool.scrollLeft = positions[pool.dataset.key];
            });
        }

        function seriesImageUrl(candidate) {
            if (candidate.Current) {
                var type = candidate.Type === 'Poster' ? 'Primary' : candidate.Type,
                    params = {
                        type: type,
                        quality: 90
                    };
                if (type === 'Backdrop') params.index = candidate.Index || 0;
                var imageUrl = api.getImageUrl(candidate.ImageItemId, params);
                return imageUrl + (imageUrl.indexOf('?') >= 0 ? '&' : '?') + 'ctsi=' + state.refreshToken;
            }
            return secure(candidate.ThumbnailUrl || candidate.Url);
        }

        function seriesCard(candidate, index) {
            var type = candidate.Type,
                current = !!candidate.Current,
                backdrop = type === 'Backdrop',
                actions = current ? removeButton(backdrop ? 'Remove this backdrop; hold Ctrl to remove all backdrops from the show' : 'Remove local ' + type, ' data-series-remove="true" data-type="' + type + '" data-index="' + (index || 0) + '"', backdrop) : applyButton();
            return '<div class="ctsi-card ' + type.toLowerCase() + (current ? ' current' : '') + ' ctsi-series-source" draggable="true" data-series-type="' + type + '" data-current="' + current + '" data-index="' + (index || 0) + '" data-provider="' + esc(candidate.Provider || '') + '" data-url="' + esc(candidate.Url || '') + '" data-image-tag="' + esc(candidate.ImageTag || '') + '"><img draggable="false" loading="lazy" referrerpolicy="no-referrer" src="' + esc(seriesImageUrl(candidate)) + '">' + labelMarkup(candidate, index) + actions + '</div>';
        }

        function seriesRow(type, images) {
            var local = images.filter(function(x) {
                    return x.Current;
                }),
                remote = images.filter(function(x) {
                    return !x.Current;
                }),
                providerContent = remote.length ? remote.map(function(x, i) {
                    return seriesCard(x, i);
                }).join('') : '<span>No provider images</span>';

            function lane(currentContent, index, extraClass) {
                return '<div class="ctsi-lane ' + type.toLowerCase() + (extraClass ? ' ' + extraClass : '') + '"><div class="ctsi-workspace"><div class="ctsi-slot-wrap ctsi-current"><div class="ctsi-slot ctsi-series-target" data-type="' + type + '" data-series-type="' + type + '"' + (index === undefined ? '' : ' data-index="' + index + '"') + '>' + currentContent + '</div></div></div><div class="ctsi-pool" data-key="series|' + type + '"><div class="ctsi-strip ' + type.toLowerCase() + '">' + providerContent + '</div></div></div>';
            }
            var rows = '';
            if (type === 'Backdrop') {
                for (var n = 0; n < local.length; n++) {
                    var backdrop = local[n],
                        index = backdrop.Index === undefined ? n : backdrop.Index;
                    rows += lane(seriesCard(backdrop, index), index);
                }
                var nextIndex = 0;
                while (local.some(function(backdrop, n) {
                        return (backdrop.Index === undefined ? n : backdrop.Index) === nextIndex;
                    })) nextIndex++;
                rows += lane('<span>＋ Add backdrop</span>', nextIndex, 'ctsi-backdrop-add');
            } else {
                var currentContent = local.length ? seriesCard(local[0], 0) : '<span>None</span>';
                rows = lane(currentContent, 0);
            }
            return '<section class="ctsi-season ctsi-series-season"><div class="ctsi-season-title-row"><h3>Show ' + esc(type) + '</h3></div>' + rows + '</section>';
        }

        function renderSeriesArtwork() {
            var a = state.data.SeriesArtwork,
                work = page.querySelector('#ctsiWork'),
                serverId = typeof api.serverId === 'function' ? api.serverId() : api.serverId || '',
                showHref = location.origin + '/web/index.html#!/item?id=' + encodeURIComponent(state.data.SeriesId) + '&serverId=' + encodeURIComponent(serverId),
                layout = selectedLayouts(),
                rows = '';
            if (layout.indexOf('poster') >= 0) rows += seriesRow('Poster', a.Posters || []);
            if (layout.indexOf('thumb') >= 0) rows += seriesRow('Thumb', a.Thumbs || []);
            if (layout.indexOf('banner') >= 0) rows += seriesRow('Banner', a.Banners || []);
            if (layout.indexOf('backdrop') >= 0) rows += seriesRow('Backdrop', a.Backdrops || []);
            work.innerHTML = '<div class="ctsi-show-heading"><h2><a href="' + showHref + '" target="_blank" rel="noopener">' + esc(state.data.Name) + '</a></h2><button is="emby-button" type="button" class="raised ctsi-ignore" title="Ignored shows are hidden from normal management lists">' + (state.data.Ignored ? 'Unignore' : 'Ignore') + '</button></div>' + rows;
            bindSeriesArtwork();
        }

        function seriesTargetType(target) {
            return target.dataset.type || target.dataset.seriesType || (target.closest('[data-series-type]') ? target.closest('[data-series-type]').dataset.seriesType : '');
        }

        function seriesCandidate(card) {
            return {
                Current: card.dataset.current === 'true',
                Type: card.dataset.seriesType,
                Url: card.dataset.url,
                Provider: card.dataset.provider,
                ImageItemId: state.data.SeriesId,
                Index: Number(card.dataset.index || 0),
                ImageTag: card.dataset.imageTag
            };
        }

        // Shared by drag/drop and the apply tick so both send identical requests.
        function applySeriesImage(c, dest, cell) {
            var targetIndex = cell.dataset.index;
            cell.classList.add('ctsi-applying');
            return post('Apply', {
                SeriesId: state.data.SeriesId,
                ImageType: dest,
                ImageUrl: c.Current ? null : c.Url,
                SourceItemId: c.Current ? state.data.SeriesId : null,
                SourceImageType: c.Type,
                SourceImageIndex: c.Index,
                SourceImageTag: c.ImageTag,
                ImageIndex: dest === 'Backdrop' ? (targetIndex !== undefined ? Number(targetIndex) : null) : c.Index
            }).then(function() {
                return request('Fetch', {
                    SeriesId: state.data.SeriesId,
                    SeriesOnly: true,
                    IncludeAllLanguages: includeAllLanguages()
                });
            }).then(function(data) {
                state.data.SeriesArtwork = data.SeriesArtwork;
                state.refreshToken = Date.now();
                renderSeriesArtwork();
                toast('Series ' + dest.toLowerCase() + ' updated.');
            }).catch(function(error) {
                toast('Could not apply image: ' + (error.message || error));
            }).finally(function() {
                if (cell.isConnected) cell.classList.remove('ctsi-applying');
            });
        }

        function bindSeriesArtwork() {
            page.querySelectorAll('.ctsi-series-source').forEach(function(card) {
                card.ondragstart = function(e) {
                    var type = card.dataset.seriesType,
                        payload = {
                            candidate: seriesCandidate(card),
                            sourceType: type
                        };
                    var json = JSON.stringify(payload);
                    e.dataTransfer.effectAllowed = 'copy';
                    e.dataTransfer.setData('application/json', json);
                    e.dataTransfer.setData('text/plain', json);
                    e.dataTransfer.setData('application/x-ctsi-' + type.toLowerCase(), '1');
                    e.dataTransfer.setData('application/x-ctsi-series-' + type.toLowerCase(), '1');
                };
            });
            page.querySelectorAll('.ctsi-series-target').forEach(function(cell) {
                cell.ondragover = function(e) {
                    var types = e.dataTransfer.types,
                        dest = seriesTargetType(cell),
                        ok = Array.prototype.indexOf.call(types, 'application/x-ctsi-' + dest.toLowerCase()) >= 0 || dest === 'Thumb' && Array.prototype.indexOf.call(types, 'application/x-ctsi-backdrop') >= 0;
                    if (ok) {
                        e.preventDefault();
                        cell.classList.add('drop-valid');
                        e.dataTransfer.dropEffect = 'copy';
                    }
                };
                cell.ondragleave = function(e) {
                    if (!cell.contains(e.relatedTarget)) cell.classList.remove('drop-valid');
                };
                cell.ondrop = function(e) {
                    e.preventDefault();
                    e.stopPropagation();
                    cell.classList.remove('drop-valid');
                    var payload;
                    try {
                        payload = JSON.parse(e.dataTransfer.getData('application/json') || e.dataTransfer.getData('text/plain'));
                    } catch (ignore) {
                        toast('The dragged image could not be read.');
                        return;
                    }
                    var c = payload.candidate,
                        dest = seriesTargetType(cell);
                    if (!c || c.Type !== dest && !(dest === 'Thumb' && c.Type === 'Backdrop')) {
                        toast('This image cannot be used here.');
                        return;
                    }
                    applySeriesImage(c, dest, cell);
                };
            });
            page.querySelectorAll('.ctsi-series-source img').forEach(function(img) {
                img.onerror = function() {
                    var card = img.closest('.ctsi-series-source');
                    if (card && card.dataset.current === 'true' && !card.querySelector('[data-series-remove="true"]')) {
                        var slot = card.closest('.ctsi-slot');
                        if (slot) slot.innerHTML = '<span>None</span>';
                        card.draggable = false;
                        card.classList.remove('ctsi-series-source');
                    } else if (card) card.classList.add('image-error');
                };
                watchImageSize(img.closest('.ctsi-series-source'));
            });
            page.querySelectorAll('.ctsi-series-source .ctsi-now').forEach(function(button) {
                button.onclick = function(e) {
                    e.stopPropagation();
                    var card = button.closest('.ctsi-series-source'),
                        cell = card.closest('.ctsi-lane').querySelector('.ctsi-series-target');
                    applySeriesImage(seriesCandidate(card), seriesTargetType(cell), cell);
                };
            });
            page.querySelectorAll('[data-series-remove="true"]').forEach(function(button) {
                button.onclick = function(e) {
                    e.stopPropagation();
                    button.disabled = true;
                    var type = button.dataset.type,
                        indexes = [Number(button.dataset.index || 0)];
                    if (e.ctrlKey && type === 'Backdrop') indexes = currentBackdropIndexes();
                    postDeleteSeries(type, indexes);
                };
            });
        }

        function currentBackdropIndexes() {
            return state.data.SeriesArtwork.Backdrops.filter(function(backdrop) {
                return backdrop.Current;
            }).map(function(backdrop) {
                return backdrop.Index;
            });
        }

        // Highest index first, so removing one image never renumbers one still to be removed.
        function postDeleteSeries(type, indexes) {
            indexes.slice().sort(function(a, b) {
                return b - a;
            }).reduce(function(chain, index) {
                return chain.then(function() {
                    return del('Image', {
                        SeriesId: state.data.SeriesId,
                        ImageType: type,
                        ImageIndex: index
                    });
                });
            }, Promise.resolve()).then(function() {
                return request('Fetch', {
                    SeriesId: state.data.SeriesId,
                    SeriesOnly: true
                });
            }).then(function(data) {
                state.data.SeriesArtwork = data.SeriesArtwork;
                state.refreshToken = Date.now();
                renderSeriesArtwork();
                return refreshAvailableCounts(true).then(function() {
                    return refreshFilterCounts();
                }).then(function() {
                    return discover(true, true);
                });
            }).then(function() {
                toast(indexes.length > 1 ? 'All series backdrops removed.' : 'Series ' + type.toLowerCase() + ' removed.');
            }).catch(function(error) {
                toast('Could not remove image: ' + (error.message || error));
            });
        }

        function render() {
            var work = page.querySelector('#ctsiWork'),
                poolScroll = poolScrollPositions(work),
                layout = selectedLayouts();
            if (!state.data) {
                work.innerHTML = '';
                return;
            }
            if (state.data.SeriesArtwork) {
                renderSeriesArtwork();
                return;
            }
            var count = Math.min(state.paneCount, Math.max(1, state.data.Seasons.length)),
                size = Math.ceil(state.data.Seasons.length / count),
                panes = '',
                serverId = typeof api.serverId === 'function' ? api.serverId() : api.serverId || '',
                showHref = location.origin + '/web/index.html#!/item?id=' + encodeURIComponent(state.data.SeriesId) + '&serverId=' + encodeURIComponent(serverId);
            for (var p = 0; p < count; p++) {
                var start = p * size,
                    seasons = state.data.Seasons.slice(start, Math.min((p + 1) * size, state.data.Seasons.length));
                panes += '<div class="ctsi-pane">' + seasons.map(function(s, i) {
                    return seasonMarkup(s, i, p, layout, start + i);
                }).join('') + '</div>';
            }
            work.innerHTML = '<div class="ctsi-show-heading"><h2><a href="' + showHref + '" target="_blank" rel="noopener">' + esc(state.data.Name) + '</a>' + showPreview() + '</h2><button is="emby-button" type="button" class="raised ctsi-ignore" title="Ignored shows you know will never get an image, they will be removed from the UI, will continue to raise notifications">' + (state.data.Ignored ? 'Unignore' : 'Ignore') + '</button></div><div class="ctsi-panes">' + panes + '</div>';
            restorePoolScrollPositions(work, poolScroll);
            bind();
        }

        function renderSeason(globalIndex) {
            var target = page.querySelector('.ctsi-season[data-season-index="' + globalIndex + '"]');
            if (!target) {
                render();
                return;
            }
            var poolScroll = poolScrollPositions(target),
                markup = seasonMarkup(state.data.Seasons[globalIndex], Number(target.dataset.localIndex), Number(target.dataset.paneIndex), selectedLayouts(), globalIndex);
            target.insertAdjacentHTML('afterend', markup);
            var replacement = target.nextElementSibling;
            target.remove();
            restorePoolScrollPositions(replacement, poolScroll);
            bind();
        }

        function findPoolCandidate(k, urlValue) {
            var bits = k.split('|'),
                season = state.data.Seasons.find(function(s) {
                    return s.Id === bits[0];
                }),
                items = bits[1] === 'Poster' ? season.Posters : season.Banners;
            return items.find(function(i) {
                return i.Url === urlValue;
            });
        }

        function providerKey(provider) {
            var p = String(provider || '').toLowerCase();
            if (p.indexOf('moviedb') >= 0 || p.indexOf('movie database') >= 0 || p === 'tmdb') return 'tmdb';
            if (p.indexOf('tvdb') >= 0) return 'tvdb';
            return p;
        }

        function providerShort(provider) {
            var p = providerKey(provider);
            return p === 'tmdb' ? 'TMDB' : p === 'tvdb' ? 'TVDB' : String(provider || 'Unknown');
        }

        function seasonImages(season, type) {
            return type === 'Poster' ? season.Posters : season.Banners;
        }

        function matchingProviderImages(season, type, provider) {
            var wanted = providerKey(provider);
            return seasonImages(season, type).filter(function(candidate) {
                return providerKey(candidate.Provider) === wanted;
            });
        }

        function dragPayload(card, batch) {
            var k = card.dataset.key,
                col = Number(card.dataset.col),
                candidate;
            if (card.dataset.origin === 'current') {
                var bits = k.split('|'),
                    season = state.data.Seasons.find(function(s) {
                        return s.Id === bits[0];
                    });
                candidate = currentCandidate(season, bits[1]);
            } else if (card.dataset.origin === 'compare') candidate = state.cells[cellKey(k, col)];
            else candidate = findPoolCandidate(k, card.dataset.url || card.getAttribute('data-url'));
            var payload = {
                candidate: candidate,
                sourceKey: k
            };
            if (batch && candidate && !candidate.Current) {
                var keyBits = k.split('|'),
                    sourceSeason = state.data.Seasons.find(function(s) {
                        return s.Id === keyBits[0];
                    }),
                    matches = matchingProviderImages(sourceSeason, keyBits[1], candidate.Provider),
                    position = -1;
                matches.some(function(match, index) {
                    if (match === candidate || match.Url === candidate.Url) {
                        position = index;
                        return true;
                    }
                    return false;
                });
                if (position >= 0) payload.batch = {
                    provider: candidate.Provider,
                    position: position
                };
            }
            return payload;
        }

        function insertColumn(index) {
            var moved = {};
            Object.keys(state.cells).forEach(function(old) {
                var bits = old.split('|'),
                    col = Number(bits.pop()),
                    base = bits.join('|');
                moved[cellKey(base, col >= index ? col + 1 : col)] = state.cells[old];
            });
            state.cells = moved;
            state.columnCount++;
            if (state.selectedColumn >= index) state.selectedColumn++;
        }

        function removeColumn(index) {
            if (state.columnCount <= 1) {
                toast('At least one comparison column is required.');
                return;
            }
            var moved = {};
            Object.keys(state.cells).forEach(function(old) {
                var bits = old.split('|'),
                    col = Number(bits.pop()),
                    base = bits.join('|');
                if (col !== index) moved[cellKey(base, col > index ? col - 1 : col)] = state.cells[old];
            });
            state.cells = moved;
            state.columnCount--;
            if (state.selectedColumn === index) state.selectedColumn = 0;
            else if (state.selectedColumn > index) state.selectedColumn--;
            render();
        }

        function batchToast(payload, missing) {
            return providerShort(payload.batch.provider) + ' ' + payload.candidate.Type + ' ' + (payload.batch.position + 1) + ' loaded for all seasons' + (missing ? ', some seasons missing' : '');
        }

        function batchDrop(cell, e, payload) {
            var k = cell.dataset.key,
                type = cell.dataset.type,
                sourceSeasonId = payload.sourceKey.split('|')[0],
                targetSeasonId = k.split('|')[0];
            if (sourceSeasonId !== targetSeasonId) {
                toast('Ctrl-drag must be dropped within the season where it started.');
                return;
            }
            var matches = [],
                missing = false;
            state.data.Seasons.forEach(function(season) {
                var candidate = matchingProviderImages(season, type, payload.batch.provider)[payload.batch.position];
                if (candidate) matches.push({
                    key: key(season.Id, type),
                    candidate: candidate
                });
                else missing = true;
            });
            if (cell.closest('.ctsi-current')) {
                matches.forEach(function(match) {
                    var current = page.querySelector('.ctsi-current .ctsi-slot[data-key="' + match.key + '"] .ctsi-card');
                    if (current) current.classList.add('ctsi-applying');
                });
                var chain = Promise.resolve(),
                    done = 0;
                matches.forEach(function(match) {
                    chain = chain.then(function() {
                        return applyCandidate(match.key, match.candidate);
                    }).then(function(applied) {
                        if (applied) {
                            done++;
                            markApplied(match.key);
                        }
                    });
                });
                chain.then(function() {
                    render();
                    toast(batchToast(payload, missing));
                }).catch(function(error) {
                    render();
                    toast('Apply failed after ' + done + ' image(s): ' + (error.message || error));
                });
                return;
            }
            var col = Number(cell.dataset.col);
            if (cell.closest('.ctsi-new')) {
                col = state.columnCount;
                state.columnCount++;
            } else {
                var box = cell.getBoundingClientRect(),
                    ratio = (e.clientX - box.left) / box.width;
                if (ratio < .16 || ratio > .84) {
                    col = ratio < .5 ? col : col + 1;
                    insertColumn(col);
                }
            }
            matches.forEach(function(match) {
                state.cells[cellKey(match.key, col)] = match.candidate;
            });
            render();
            toast(batchToast(payload, missing));
        }

        function drop(cell, e) {
            e.preventDefault();
            var raw = e.dataTransfer.getData('application/json') || e.dataTransfer.getData('text/plain'),
                payload;
            try {
                payload = JSON.parse(raw);
            } catch (ignore) {
                toast('The dragged image could not be read.');
                return;
            }
            var candidate = payload.candidate,
                k = cell.dataset.key,
                type = cell.dataset.type;
            if (!candidate || candidate.Type !== type) {
                toast('Only ' + type + ' candidates can be dropped here.');
                return;
            }
            if (payload.batch) {
                batchDrop(cell, e, payload);
                return;
            }
            if (cell.closest('.ctsi-current')) {
                if (candidate.Current && payload.sourceKey === k) return;
                applyCandidate(k, candidate).then(function(ok) {
                    if (!ok) return;
                    return refreshData().then(function() {
                        toast('Image applied.');
                    });
                }).catch(function(error) {
                    toast('Apply failed: ' + (error.message || error));
                });
                return;
            }
            var col = Number(cell.dataset.col);
            if (cell.closest('.ctsi-new')) {
                state.cells[cellKey(k, state.columnCount)] = candidate;
                state.columnCount++;
            } else {
                var box = cell.getBoundingClientRect(),
                    ratio = (e.clientX - box.left) / box.width;
                if (ratio < .16 || ratio > .84) {
                    var insert = ratio < .5 ? col : col + 1;
                    insertColumn(insert);
                    state.cells[cellKey(k, insert)] = candidate;
                } else state.cells[cellKey(k, col)] = candidate;
            }
            render();
        }

        function applyCandidate(k, candidate) {
            if (!candidate) {
                toast('That comparison cell is empty.');
                return Promise.resolve(false);
            }
            var bits = k.split('|');
            if (candidate.Current && candidate.ImageItemId === bits[0]) {
                toast('Current image is already applied.');
                return Promise.resolve(false);
            }
            var slot = page.querySelector('.ctsi-current .ctsi-slot[data-key="' + k + '"]');
            if (slot) slot.classList.add('ctsi-applying');
            return post('Apply', {
                SeasonId: bits[0],
                ImageType: bits[1],
                ImageUrl: candidate.Current ? null : candidate.Url,
                SourceItemId: candidate.Current ? candidate.ImageItemId : null
            }).then(function() {
                return true;
            }).finally(function() {
                if (slot && slot.isConnected) slot.classList.remove('ctsi-applying');
            });
        }

        function markApplied(k) {
            var bits = k.split('|'),
                season = state.data.Seasons.find(function(s) {
                    return s.Id === bits[0];
                });
            if (!season) return;
            if (bits[1] === 'Poster') {
                season.CurrentPoster = true;
                season.CurrentPosterItemId = season.Id;
                season.CurrentPosterTag = null;
            } else {
                season.CurrentBanner = true;
                season.CurrentBannerItemId = season.Id;
                season.CurrentBannerTag = null;
            }
            state.refreshToken = Date.now();
        }

        function removeCurrent(k) {
            var bits = k.split('|');
            return del('Image', {
                SeasonId: bits[0],
                ImageType: bits[1]
            }).then(function() {
                return refreshData();
            }).then(function() {
                toast('Image removed from Emby.');
            });
        }

        function removeCurrentFromAll(type) {
            var seasons = state.data.Seasons.filter(function(season) {
                    return type === 'Poster' ? season.CurrentPoster : season.CurrentBanner;
                }),
                done = 0,
                chain = Promise.resolve();
            if (!seasons.length) {
                toast('No season has a current ' + type.toLowerCase() + ' image.');
                return Promise.resolve();
            }
            page.querySelectorAll('.ctsi-current .ctsi-slot[data-type="' + type + '"] .ctsi-card').forEach(function(card) {
                card.classList.add('ctsi-applying');
            });
            seasons.forEach(function(season) {
                chain = chain.then(function() {
                    return del('Image', {
                        SeasonId: season.Id,
                        ImageType: type
                    });
                }).then(function() {
                    done++;
                });
            });
            return chain.then(function() {
                return refreshData();
            }).then(function() {
                toast(done + ' ' + type.toLowerCase() + ' image(s) removed from all seasons.');
            }).catch(function(error) {
                render();
                toast('Remove failed after ' + done + ' image(s): ' + (error.message || error));
            });
        }

        function clearCandidateFromAll(k, col) {
            var type = k.split('|')[1],
                done = 0;
            state.data.Seasons.forEach(function(season) {
                var candidateKey = cellKey(key(season.Id, type), col);
                if (state.cells[candidateKey]) {
                    delete state.cells[candidateKey];
                    done++;
                }
            });
            render();
            toast(done + ' ' + type.toLowerCase() + ' candidate(s) cleared from all seasons.');
        }

        function fetchArgs(seriesId, seasonId) {
            var args = {
                SeriesId: seriesId,
                IncludeAllLanguages: includeAllLanguages()
            };
            if (seasonId) args.SeasonId = seasonId;
            return args;
        }

        function refreshData() {
            if (!state.data) return Promise.resolve();
            var seriesId = state.data.SeriesId,
                wasSeries = !!state.data.SeriesArtwork,
                seriesName = state.data.Name,
                ignored = !!state.data.Ignored;
            markProvidersPending();
            var load = wasSeries ? request('Fetch', Object.assign(fetchArgs(seriesId), {
                SeriesOnly: true,
                RefreshProviders: true
            })) : request('Show', {
                SeriesId: seriesId
            }).then(function(show) {
                return loadShowDetails(show);
            });
            return load.then(function(x) {
                if (wasSeries) {
                    state.data = {
                        SeriesId: x.SeriesId,
                        Name: x.Name || seriesName,
                        SeriesArtwork: x.SeriesArtwork,
                        Ignored: ignored
                    };
                    state.refreshToken = Date.now();
                    render();
                }
                var warning = wasSeries ? '' : providerWarnings(state.data);
                if (warning) toast(warning);
                return refreshAvailableCounts(true).then(function() {
                    return refreshFilterCounts();
                }).then(function() {
                    return discover(true, true);
                });
            });
        }

        function applyAll() {
            var jobs = [],
                layout = selectedLayouts(),
                types = layout.length === 1 && layout[0] === 'banner' ? ['Banner'] : layout.length === 1 && layout[0] === 'poster' ? ['Poster'] : ['Poster', 'Banner'];
            state.data.Seasons.forEach(function(s) {
                types.forEach(function(type) {
                    var k = key(s.Id, type),
                        candidate = state.cells[cellKey(k, state.selectedColumn)];
                    if (candidate && !candidate.Current) jobs.push({
                        key: k,
                        candidate: candidate
                    });
                });
            });
            page.querySelectorAll('.ctsi-compare .ctsi-slot[data-col="' + state.selectedColumn + '"] .ctsi-card').forEach(function(card) {
                card.classList.add('ctsi-applying');
            });
            jobs.forEach(function(job) {
                var current = page.querySelector('.ctsi-current .ctsi-slot[data-key="' + job.key + '"] .ctsi-card');
                if (current) current.classList.add('ctsi-applying');
            });
            page.querySelectorAll('.ctsi-apply-all').forEach(function(button) {
                button.disabled = true;
            });
            var chain = Promise.resolve(),
                done = 0;
            jobs.forEach(function(job) {
                chain = chain.then(function() {
                    return applyCandidate(job.key, job.candidate);
                }).then(function(applied) {
                    if (applied) {
                        done++;
                        markApplied(job.key);
                    }
                });
            });
            chain.then(function() {
                render();
                toast(done + ' image(s) applied from the selected comparison column.');
            }).catch(function(e) {
                render();
                toast('Apply failed after ' + done + ' image(s): ' + (e.message || e));
            });
        }

        function pendingDiagnostic(provider) {
            return {
                Provider: provider,
                Status: 'Pending',
                Message: 'Waiting to fetch provider metadata…',
                SupportsPosters: true,
                SupportsBanners: true,
                PosterCount: 0,
                BannerCount: 0
            };
        }

        function pendingSeason(summary) {
            return {
                Id: summary.Id,
                Name: summary.Name,
                Number: summary.Number,
                CurrentPoster: summary.CurrentPoster,
                CurrentBanner: summary.CurrentBanner,
                CurrentPosterItemId: summary.Id,
                CurrentBannerItemId: summary.Id,
                CurrentPosterTag: summary.CurrentPosterTag,
                CurrentBannerTag: summary.CurrentBannerTag,
                Posters: [],
                Banners: [],
                ProviderDiagnostics: [pendingDiagnostic('TheMovieDb'), pendingDiagnostic('TheTVDB')]
            };
        }

        function loadShow(show) {
            if (!show) return;
            var generation = ++state.showLoadGeneration,
                search = page.querySelector('#ctsiSearch');
            search.value = show.Name;
            state.searchDirty = false;
            state.searchSuggesting = false;
            showSearchResults();
            search.blur();
            if (page.querySelector('#ctsiLevel').value === 'series') {
                setLoading(true, 'Fetching fresh series artwork for ' + show.Name + '…');
                request('Fetch', {
                    SeriesId: show.Id,
                    SeriesOnly: true,
                    IncludeAllLanguages: includeAllLanguages(),
                    RefreshProviders: true
                }).then(function(data) {
                    if (generation === state.showLoadGeneration) {
                        state.data = {
                            SeriesId: data.SeriesId,
                            Name: data.Name,
                            SeriesArtwork: data.SeriesArtwork,
                            Ignored: !!show.Ignored
                        };
                        render();
                        setLoading(false, 'Loaded fresh series artwork.');
                    }
                }).catch(function(e) {
                    if (generation === state.showLoadGeneration) {
                        setLoading(false, 'Could not load ' + show.Name + '.');
                        toast('Series artwork load failed: ' + (e.message || e));
                    }
                });
                return;
            }
            setLoading(true, 'Loading seasons for ' + show.Name + '…');
            request('Show', {
                SeriesId: show.Id
            }).then(function(details) {
                if (generation === state.showLoadGeneration) {
                    loadShowDetails(details);
                    state.data.Ignored = !!details.Ignored;
                    render();
                }
            }).catch(function(e) {
                if (generation === state.showLoadGeneration) {
                    setLoading(false, 'Could not load ' + show.Name + '.');
                    toast('Show load failed: ' + (e.message || e));
                }
            });
        }

        function loadShowDetails(show) {
            var isSame = state.data && state.data.SeriesId === show.Id,
                started = Date.now(),
                generation = ++state.loadGeneration,
                summaries = show.Seasons || [];
            if (!isSame) {
                state.columnCount = 1;
                state.paneCount = 1;
                state.cells = {};
                state.selectedColumn = 0;
            }
            state.data = {
                SeriesId: show.Id,
                Name: show.Name,
                Ignored: !!show.Ignored,
                CorrelationId: null,
                Seasons: summaries.map(pendingSeason)
            };
            render();
            setLoading(true, 'Preparing ' + summaries.length + ' season' + (summaries.length === 1 ? '' : 's') + ' for provider metadata…');
            var completed = 0,
                chain = Promise.resolve();
            summaries.forEach(function(summary, index) {
                chain = chain.then(function() {
                    if (generation !== state.loadGeneration) throw {
                        cancelled: true
                    };
                    setLoading(true, 'Fetching season ' + (index + 1) + ' of ' + summaries.length + ' (' + summary.Name + '): TMDB and TVDB…');
                    return request('Fetch', fetchArgs(show.Id, summary.Id));
                }).then(function(x) {
                    if (generation !== state.loadGeneration) throw {
                        cancelled: true
                    };
                    if (x.Seasons && x.Seasons[0]) state.data.Seasons[index] = x.Seasons[0];
                    state.data.CorrelationId = x.CorrelationId;
                    completed++;
                    state.refreshToken = Date.now();
                    renderSeason(index);
                    setLoading(true, 'Loaded ' + completed + ' of ' + summaries.length + ' seasons; ' + (summaries.length - completed) + ' remaining…');
                });
            });
            return chain.then(function() {
                if (generation !== state.loadGeneration) return;
                return refreshAvailableCounts(true).then(function() {
                    return refreshFilterCounts();
                }).then(function() {
                    return discover(true, true);
                }).catch(function(e) {
                    console.warn('Could not refresh availability after loading show:', e);
                });
            }).then(function() {
                if (generation !== state.loadGeneration) return;
                var warning = providerWarnings(state.data);
                setLoading(false, 'Loaded ' + completed + ' seasons in ' + ((Date.now() - started) / 1000).toFixed(1) + 's.' + (warning ? ' Some provider requests need attention.' : ' Off-screen images load as you scroll.'));
                if (warning) toast(warning);
                return state.data;
            }).catch(function(e) {
                if (e && e.cancelled) return;
                setLoading(false, 'Fetch stopped after ' + completed + ' of ' + summaries.length + ' seasons.');
                toast('Fetch failed: ' + (e.message || e));
                throw e;
            });
        }

        function synchronizePool(p) {
            if (state.syncing && state.scrollSource !== p) return;
            state.syncing = true;
            state.scrollSource = p;
            var max = p.scrollWidth - p.clientWidth;
            state.scrollRatio = max ? p.scrollLeft / max : 0;
            if (!state.scrollFrame) state.scrollFrame = requestAnimationFrame(function() {
                state.scrollFrame = 0;
                page.querySelectorAll('.ctsi-pool').forEach(function(q) {
                    if (q !== state.scrollSource) {
                        var target = state.scrollRatio * (q.scrollWidth - q.clientWidth);
                        if (Math.abs(q.scrollLeft - target) > .5) q.scrollLeft = target;
                    }
                });
                clearTimeout(state.syncTimer);
                state.syncTimer = setTimeout(function() {
                    state.syncing = false;
                    state.scrollSource = null;
                }, 45);
            });
        }

        function dragStatus(cell, dataTransfer) {
            var types = dataTransfer.types,
                typeValid = Array.prototype.indexOf.call(types, 'application/x-ctsi-' + cell.dataset.type.toLowerCase()) >= 0,
                batch = Array.prototype.indexOf.call(types, 'application/x-ctsi-all-seasons') >= 0,
                targetSeason = cell.closest('.ctsi-season'),
                sameSeason = targetSeason && Array.prototype.indexOf.call(types, 'application/x-ctsi-season-' + targetSeason.dataset.seasonIndex) >= 0;
            return {
                valid: typeValid && (!batch || sameSeason),
                batch: batch,
                sameSeason: sameSeason
            };
        }

        function clearDropClasses(cell) {
            cell.classList.remove('edge-left', 'edge-right', 'drop-valid', 'drop-invalid', 'drop-cross-season', 'drop-all-seasons');
        }

        // Drag preview for a multi-image drag: the tile with three ghosts cascaded behind it.
        function setBatchDragImage(e, card) {
            var rect = card.getBoundingClientRect(),
                step = 8,
                layers = 3,
                stack = document.createElement('div'),
                tile = card.cloneNode(true);
            stack.className = 'ctsi-drag-stack';
            stack.style.width = rect.width + step * layers + 'px';
            stack.style.height = rect.height + step * layers + 'px';
            for (var n = layers; n >= 1; n--) {
                var ghost = document.createElement('div');
                ghost.className = 'ctsi-drag-ghost';
                ghost.style.cssText = 'left:' + n * step + 'px;top:' + n * step + 'px;width:' + rect.width + 'px;height:' + rect.height + 'px;opacity:' + (1 - n * .2);
                stack.appendChild(ghost);
            }
            tile.classList.add('ctsi-drag-all');
            tile.style.cssText = 'left:0;top:0;width:' + rect.width + 'px;height:' + rect.height + 'px';
            tile.querySelectorAll('img').forEach(function(img) {
                img.loading = 'eager';
            });
            stack.appendChild(tile);
            page.appendChild(stack);
            e.dataTransfer.setDragImage(stack, e.clientX - rect.left, e.clientY - rect.top);
            setTimeout(function() {
                stack.remove();
            }, 0);
        }

        function bind() {
            page.querySelectorAll('.ctsi-card').forEach(function(card) {
                card.ondragstart = function(e) {
                    var data = dragPayload(card, e.ctrlKey),
                        payload = JSON.stringify(data),
                        type = data.candidate.Type.toLowerCase(),
                        season = card.closest('.ctsi-season');
                    e.dataTransfer.setData('application/json', payload);
                    e.dataTransfer.setData('text/plain', payload);
                    e.dataTransfer.setData('application/x-ctsi-' + type, '1');
                    if (season) e.dataTransfer.setData('application/x-ctsi-season-' + season.dataset.seasonIndex, '1');
                    if (data.batch) {
                        setBatchDragImage(e, card);
                        e.dataTransfer.setData('application/x-ctsi-all-seasons', '1');
                        card.classList.add('ctsi-drag-all');
                        page.classList.add('ctsi-ctrl-down');
                    }
                };
                card.ondragend = function(e) {
                    card.classList.remove('ctsi-drag-all');
                    if (!e.ctrlKey) page.classList.remove('ctsi-ctrl-down');
                    page.querySelectorAll('.ctsi-slot').forEach(clearDropClasses);
                };
                var img = card.querySelector('img');
                img.draggable = false;
                img.onerror = function() {
                    var fallback = img.dataset.fallback;
                    if (fallback && img.src !== fallback) {
                        img.dataset.fallback = '';
                        img.src = fallback;
                    } else card.classList.add('image-error');
                };
                watchImageSize(card);
                var now = card.querySelector('.ctsi-now');
                if (now) now.onclick = function(e) {
                    e.stopPropagation();
                    applyCandidate(card.dataset.key, dragPayload(card).candidate).then(function(ok) {
                        if (ok) return refreshData();
                    }).then(function() {
                        toast('Image applied.');
                    });
                };
                var remove = card.querySelector('.ctsi-remove-current');
                if (remove) remove.onclick = function(e) {
                    e.stopPropagation();
                    remove.disabled = true;
                    if (e.ctrlKey) {
                        removeCurrentFromAll(card.dataset.key.split('|')[1]);
                        return;
                    }
                    removeCurrent(card.dataset.key).catch(function(error) {
                        remove.disabled = false;
                        toast('Remove failed: ' + (error.message || error));
                    });
                };
                var clear = card.querySelector('.ctsi-clear');
                if (clear) clear.onclick = function(e) {
                    e.stopPropagation();
                    if (e.ctrlKey) {
                        clearCandidateFromAll(card.dataset.key, Number(card.dataset.col));
                        return;
                    }
                    delete state.cells[cellKey(card.dataset.key, Number(card.dataset.col))];
                    render();
                };
            });
            var showHeading = page.querySelector('.ctsi-show-heading h2'),
                showLink = showHeading && showHeading.querySelector('a');
            if (showLink) {
                showLink.onclick = function() {
                    showHeading.classList.add('ctsi-preview-suppressed');
                    showLink.blur();
                };
                showHeading.onmouseleave = function() {
                    showHeading.classList.remove('ctsi-preview-suppressed');
                };
            }
            page.querySelectorAll('.ctsi-compare .ctsi-slot,.ctsi-new .ctsi-slot').forEach(function(cell) {
                cell.ondragover = function(e) {
                    e.preventDefault();
                    var status = dragStatus(cell, e.dataTransfer);
                    cell.classList.toggle('drop-valid', status.valid);
                    cell.classList.toggle('drop-invalid', !status.valid);
                    cell.classList.toggle('drop-cross-season', status.valid && !status.sameSeason);
                    cell.classList.toggle('drop-all-seasons', status.valid && status.batch);
                    e.dataTransfer.dropEffect = status.valid ? 'copy' : 'none';
                    if (status.valid && cell.closest('.ctsi-compare')) {
                        var b = cell.getBoundingClientRect(),
                            r = (e.clientX - b.left) / b.width;
                        cell.classList.toggle('edge-left', r < .16);
                        cell.classList.toggle('edge-right', r > .84);
                    }
                };
                cell.ondragleave = function() {
                    clearDropClasses(cell);
                };
                cell.ondrop = function(e) {
                    clearDropClasses(cell);
                    drop(cell, e);
                };
            });
            page.querySelectorAll('.ctsi-new .ctsi-slot').forEach(function(cell) {
                cell.onclick = function() {
                    insertColumn(state.columnCount);
                    render();
                };
            });
            page.querySelectorAll('.ctsi-header-select').forEach(function(b) {
                b.onclick = function() {
                    state.selectedColumn = Number(b.dataset.col);
                    render();
                };
            });
            page.querySelectorAll('.ctsi-header-remove').forEach(function(b) {
                b.onclick = function() {
                    removeColumn(Number(b.dataset.col));
                };
            });
            page.querySelectorAll('.ctsi-apply-all').forEach(function(b) {
                b.onclick = applyAll;
            });
            page.querySelectorAll('.ctsi-provider-retry').forEach(function(b) {
                b.onclick = function() {
                    b.disabled = true;
                    setLoading(true, 'Retrying provider requests…');
                    refreshData().then(function() {
                        setLoading(false, 'Provider retry completed.');
                    }).catch(function(e) {
                        setLoading(false, 'Provider retry failed.');
                        toast('Retry failed: ' + (e.message || e));
                    });
                };
            });
            var less = page.querySelector('.ctsi-pane-less'),
                more = page.querySelector('.ctsi-pane-more');
            if (less) less.onclick = function() {
                state.paneCount = Math.max(1, state.paneCount - 1);
                render();
            };
            if (more) more.onclick = function() {
                state.paneCount = Math.min(state.data.Seasons.length, state.paneCount + 1);
                render();
            };
            page.querySelectorAll('.ctsi-pool').forEach(function(p) {
                p.onwheel = function(e) {
                    if (e.shiftKey) {
                        e.preventDefault();
                        p.scrollLeft += e.deltaY;
                    }
                };
                p.onscroll = function() {
                    synchronizePool(p);
                };
            });
        }
        var search = page.querySelector('#ctsiSearch'),
            searchLabel = page.querySelector('.ctsi-combobox'),
            searchHandle = page.querySelector('#ctsiSearchHandle'),
            searchResults = page.querySelector('#ctsiShows');
        page.addEventListener('dragover', function(e) {
            var cell = e.target.closest('.ctsi-current .ctsi-slot');
            if (!cell || cell.closest('.ctsi-series-season')) return;
            e.preventDefault();
            var status = dragStatus(cell, e.dataTransfer);
            cell.classList.toggle('drop-valid', status.valid);
            cell.classList.toggle('drop-invalid', !status.valid);
            cell.classList.toggle('drop-all-seasons', status.valid && status.batch);
            e.dataTransfer.dropEffect = status.valid ? 'copy' : 'none';
        });
        page.addEventListener('dragleave', function(e) {
            var cell = e.target.closest('.ctsi-current .ctsi-slot');
            if (cell && !cell.closest('.ctsi-series-season')) clearDropClasses(cell);
        });
        page.addEventListener('drop', function(e) {
            var cell = e.target.closest('.ctsi-current .ctsi-slot');
            if (!cell || cell.closest('.ctsi-series-season')) return;
            clearDropClasses(cell);
            drop(cell, e);
        });
        page.addEventListener('click', function(e) {
            var next = e.target.closest('.ctsi-next-missing');
            if (next) {
                var section = next.closest('.ctsi-season'),
                    start = Number(section.dataset.seasonIndex),
                    type = next.dataset.type,
                    found = -1;
                for (var i = start + 1; i < state.data.Seasons.length; i++) {
                    if (type === 'Poster' ? !state.data.Seasons[i].CurrentPoster : !state.data.Seasons[i].CurrentBanner) {
                        found = i;
                        break;
                    }
                }
                if (found < 0)
                    for (var j = 0; j <= start; j++) {
                        if (type === 'Poster' ? !state.data.Seasons[j].CurrentPoster : !state.data.Seasons[j].CurrentBanner) {
                            found = j;
                            break;
                        }
                    }
                var target = page.querySelector('.ctsi-season[data-season-index="' + found + '"]');
                if (target) target.scrollIntoView({
                    behavior: 'smooth',
                    block: 'center'
                });
                else toast('No season is missing a ' + type.toLowerCase() + '.');
                return;
            }
            var ignore = e.target.closest('.ctsi-ignore');
            if (ignore && state.data) {
                ignore.disabled = true;
                post('Ignore', {
                    SeriesId: state.data.SeriesId,
                    Ignored: !state.data.Ignored
                }).then(function() {
                    state.data.Ignored = !state.data.Ignored;
                    render();
                    refreshAvailableCounts(true).then(function() {
                        return refreshFilterCounts();
                    }).then(function() {
                        discover(true, true);
                    });
                    toast(state.data.Ignored ? 'Show ignored.' : 'Show is no longer ignored.');
                }).catch(function(error) {
                    ignore.disabled = false;
                    toast('Could not change ignored state: ' + (error.message || error));
                });
            }
        });

        function updateAvailableOption() {
            var x = state.availability;
            if (!x) return;
            var options = {
                'show-availableposter': ['AvailableSeriesPosterShows'],
                'season-availableposter': ['AvailablePosterShows'],
                'season-availableposterspecial': ['AvailablePosterShowsIncludingSpecials'],
                'show-availablethumb': ['AvailableSeriesThumbShows'],
                'show-availablebanner': ['AvailableSeriesBannerShows'],
                'season-availablebanner': ['AvailableBannerShows'],
                'season-availablebannerspecial': ['AvailableBannerShowsIncludingSpecials'],
                'show-availablebackdrop': ['AvailableSeriesBackdropShows']
            };
            var labels = {
                'show-availableposter': 'Missing Show Poster Available',
                'season-availableposter': 'Missing Season Poster Available',
                'season-availableposterspecial': 'Missing Season Poster Available (S)',
                'show-availablethumb': 'Missing Show Thumb Available',
                'show-availablebanner': 'Missing Show Banner Available',
                'season-availablebanner': 'Missing Season Banner Available',
                'season-availablebannerspecial': 'Missing Season Banner Available (S)',
                'show-availablebackdrop': 'Missing Show Backdrop Available'
            };
            Object.keys(options).forEach(function(name) {
                var option = page.querySelector('#ctsiFilter option[value="' + name + '"]');
                if (!option) return;
                var count = x[options[name][0]] || 0;
                option.disabled = false;
                option.textContent = x.Ready ? labels[name] + ' (' + count + ')' : labels[name] + ' (cache ' + Number(x.Progress || 0).toFixed(0) + '%)';
            });
        }

        function refreshAvailableCounts(force) {
            var generation = state.availabilityGeneration = (state.availabilityGeneration || 0) + 1,
                level = page.querySelector('#ctsiLevel').value,
                allLanguages = includeAllLanguages();
            return request('Availability', {
                RefreshLiveState: !!force,
                IncludeAllLanguages: allLanguages
            }).then(function(x) {
                if (generation === state.availabilityGeneration && level === page.querySelector('#ctsiLevel').value && allLanguages === includeAllLanguages()) {
                    state.availability = x;
                    updateAvailableOption();
                }
                return x;
            });
        }

        var availabilityPoll = null;

        function startAvailabilityPolling() {
            if (availabilityPoll) return;
            var poll = availabilityPoll = {
                timer: 0
            };
            (function tick() {
                refreshAvailableCounts(true).then(function(x) {
                    if (poll !== availabilityPoll) return;
                    if (x.Building && !page.classList.contains('ctsi-loading')) page.querySelector('#ctsiStatus').textContent = 'Available cache building: ' + Number(x.Progress || 0).toFixed(0) + '%, continue using plugin as normal.';
                    if (page.querySelector('#ctsiFilter').value !== 'all') discover(true, true);
                }).catch(function(error) {
                    console.warn('Availability poll failed:', error);
                }).then(function() {
                    if (poll === availabilityPoll) poll.timer = setTimeout(tick, 15000);
                });
            })();
        }

        function stopAvailabilityPolling() {
            if (!availabilityPoll) return;
            clearTimeout(availabilityPoll.timer);
            availabilityPoll = null;
        }
        page.addEventListener('viewshow', startAvailabilityPolling);
        page.addEventListener('viewhide', stopAvailabilityPolling);
        page.addEventListener('viewdestroy', stopAvailabilityPolling);
        page.querySelector('#ctsiFilter').addEventListener('change', function() {
            search.value = '';
            state.searchSuggesting = false;
            state.searchDirty = false;
            discover(true, true);
        });
        search.addEventListener('input', function() {
            state.searchDirty = true;
            state.searchSuggesting = true;
            discover(true);
        });
        search.addEventListener('keydown', function(e) {
            if (e.key === 'Enter') {
                e.preventDefault();
                var name = search.value,
                    show = state.shows.find(function(x) {
                        return x.Name === name;
                    }) || state.shows[0];
                loadShow(show);
            } else if (e.key === 'Escape') {
                state.searchSuggesting = false;
                showSearchResults();
            }
        });
        searchHandle.addEventListener('click', function() {
            if (state.searchSuggesting) {
                state.searchSuggesting = false;
                showSearchResults();
                return;
            }
            state.searchSuggesting = true;
            if (!state.searchDirty) discover(true, true);
            else if (state.showQueryKey !== currentShowQueryKey() || !state.shows.length) discover(true);
            else showSearchResults();
        });

        function selectSearchResult(result) {
            if (!result) return;
            var show = state.shows.find(function(x) {
                return String(x.Id) === String(result.dataset.id);
            });
            loadShow(show);
        }
        searchResults.addEventListener('mousedown', function(e) {
            var result = e.target.closest('.ctsi-search-result');
            if (!result) return;
            e.preventDefault();
            selectSearchResult(result);
        });
        searchResults.addEventListener('click', function(e) {
            selectSearchResult(e.target.closest('.ctsi-search-result'));
        });
        searchResults.addEventListener('scroll', function() {
            if (state.searchSuggesting && !state.showLoading && state.shows.length < state.showTotal && searchResults.scrollTop + searchResults.clientHeight >= searchResults.scrollHeight - 60) discover(false);
        });
        searchLabel.addEventListener('focusout', function(e) {
            if (searchLabel.contains(e.relatedTarget)) return;
            state.searchSuggesting = false;
            showSearchResults();
            searchHandle.setAttribute('aria-expanded', 'false');
        });


        layoutSelect().addEventListener('change', function() {
            var level = currentLevel();
            layoutPreferences[level] = layoutValue();
            post('Settings', level === 'series' ? {
                    ArtworkLayoutSeries: layoutPreferences.series
                } : {
                    ArtworkLayoutSeason: layoutPreferences.season
                })
                .catch(function(error) {
                    toast('Could not save layout preference: ' + (error.message || error));
                });
            render();
            updateAvailableOption();
        });

        var notificationSelects = Array.prototype.slice.call(page.querySelectorAll('select[data-setting]'));
        notificationSelects.forEach(function(select) {
            var saved = [],
                latest = 0,
                queue = Promise.resolve();
            select.loadValue = function(csv) {
                saved = csvValues(select, csv);
                setSelection(select, saved);
            };
            select.addEventListener('change', function() {
                var name = select.dataset.setting,
                    request = ++latest,
                    values = select.getValues().slice(),
                    body = {};
                body[name] = values.join(',');
                queue = queue.then(function() {
                    return post('Settings', body);
                }).then(function() {
                    saved = values;
                    if (request === latest) toast('Notification preference saved.');
                }).catch(function(error) {
                    if (request === latest) setSelection(select, saved);
                    toast('Could not save notification preference: ' + (error.message || error));
                });
            });
        });

        var appliedAllLanguages = false;
        page.querySelector('#ctsiOptions').addEventListener('change', function() {
            page.classList.toggle('ctsi-hide-labels', this.getValues().indexOf('labels') < 0);
            var allLanguages = includeAllLanguages();
            if (allLanguages === appliedAllLanguages) return;
            appliedAllLanguages = allLanguages;
            if (!state.data) return;
            setLoading(true, allLanguages ? 'Showing cached images in all languages…' : 'Filtering cached images to the current language…');
            refreshData().then(function() {
                setLoading(false, 'Language filter updated from the provider cache.');
            }).catch(function(e) {
                setLoading(false, 'Language refresh failed.');
                toast('Language refresh failed: ' + (e.message || e));
            });
        });

        var tabs = Array.prototype.slice.call(page.querySelectorAll('.ctsi-tabs [role="tab"]'));
        tabs.forEach(function(tab) {
            tab.addEventListener('click', function() {
                tabs.forEach(function(other) {
                    var selected = other === tab;
                    other.classList.toggle('button-submit', selected);
                    other.setAttribute('aria-selected', String(selected));
                    page.querySelector('#' + other.dataset.panel).hidden = !selected;
                });
            });
        });

        var allFilterOptions = Array.prototype.slice.call(page.querySelector('#ctsiFilter').options);

        // Emby's action sheet lists every option, including hidden ones, so only the level's options may be attached.
        function showFiltersForLevel(level) {
            var filter = page.querySelector('#ctsiFilter'),
                prefix = level === 'series' ? 'show-' : 'season-';
            filter.textContent = '';
            allFilterOptions.forEach(function(option) {
                if (option.value === 'all' || option.value === 'ignored' || option.value.indexOf(prefix) === 0) filter.appendChild(option);
            });
            updateAvailableOption();
        }
        page.querySelector('#ctsiLevel').addEventListener('change', function() {
            var level = this.value,
                filter = page.querySelector('#ctsiFilter');
            showFiltersForLevel(level);
            applyLayoutPreference(level);
            filter.value = 'all';
            refreshFilterCounts();
            var active = state.data ? {
                Id: state.data.SeriesId,
                Name: state.data.Name
            } : null;
            if (active) {
                search.value = active.Name;
                loadShow(active);
            } else {
                search.value = '';
                state.data = null;
                render();
                discover(true);
            }
        })
        applyLayoutPreference('season');
        showFiltersForLevel(currentLevel());

        request('Settings').then(function(x) {
            notificationSelects.forEach(function(select) {
                select.loadValue(settingValue(x, select.dataset.setting, ''));
            });
            layoutPreferences.season = settingValue(x, 'ArtworkLayoutSeason', layoutPreferences.season);
            layoutPreferences.series = settingValue(x, 'ArtworkLayoutSeries', layoutPreferences.series);
            applyLayoutPreference(currentLevel());
            page.querySelector('#ctsiNotificationSchedule').textContent = 'Availability is rechecked every ' + Number(settingValue(x, 'AvailabilityCacheDays', 14)) + ' days.';
        });
        startAvailabilityPolling();
        refreshFilterCounts();
        discover(true);
    }
    return Controller;
});