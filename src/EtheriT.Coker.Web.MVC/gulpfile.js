var gulp = require('gulp');
var path = require('path');
var fs = require('fs');
var crypto = require('node:crypto');
var { Readable } = require('node:stream');
var merge = require("merge-stream");
var globby = require('globby');

var concat = require('gulp-concat');
var less = require('gulp-less');
var uglify = require('gulp-uglify-es').default;
var cleanCss = require('gulp-clean-css');

var postcss = require("gulp-postcss");
var url = require("postcss-url");

var bundleConfig = require(path.resolve(__dirname, 'bundles.json')); var production = false;
const { watch } = require('gulp');
const { Transform } = require('node:stream');

var styleEntries = {};
var scriptEntries = {};
var scriptBundleOptions = {};
var scriptMappingEntries = {};
var scriptCachePath = path.join(__dirname, 'obj/gulp-script-cache.json');
var scriptCache = {};
try {
	scriptCache = JSON.parse(fs.readFileSync(scriptCachePath, 'utf8'));
	if (!scriptCache || Array.isArray(scriptCache) || typeof scriptCache !== 'object') scriptCache = {};
} catch (error) {
	if (error.code !== 'ENOENT') console.warn('Gulp script cache will be rebuilt:', error.message);
}

function fileDigest(file) {
	return crypto.createHash('sha256').update(fs.readFileSync(file)).digest('hex');
}

function completedStream() {
	return Readable.from([], { objectMode: true });
}

// Build configuration is fixed for the lifetime of this gulp process.
var scriptCacheConfig = [__filename, path.join(__dirname, 'bundles.json')]
	.concat(['package.json', 'yarn.lock', 'package-lock.json'].map(function (name) {
		return path.join(__dirname, name);
	})).map(function (file) { return fs.existsSync(file) ? fileDigest(file) : null; });

var viewScripts = globby.sync([
	'./wwwroot/lib/Coker*/**/*.js',
	'./wwwroot/lib/bootstrap/iconpicker/js/iconset/fontawesome6-2-1.js',
	'./wwwroot/lib/bootstrap/iconpicker/js/iconset/google_Material_Symbols_Outlined.js',
	'!./wwwroot/lib/Coker*/**/*.min.js',
	'./wwwroot/js/**/*.js',
	'!./wwwroot/js/devextreme/**/*.js',
	'!./wwwroot/js/**/*.min.js',
	'!./wwwroot/js/CokerCore/_coker.intellisense.js',
]);

var viewStyles = globby.sync([
	'./wwwroot/css/**/*.css',
	'./wwwroot/css/**/*.less',
	'./wwwroot/lib/Coker*/**/*.less',
	'./wwwroot/lib/Coker*/**/*.css',
	'!./wwwroot/css/devextreme/**/*.css',
	'!./wwwroot/css/**/*.min.css',
	'!./wwwroot/lib/Coker*/**/*.min.css',
]);

function processInputDefinition(input) {
	var result = [];
	for (var i = 0; i < input.length; i++) {
		var url = input[i];
		if (url.startsWith('!')) {
			result.push('!' + path.resolve(__dirname, url.substring(1)));
		} else {
			result.push(path.resolve(__dirname, url));
		}
	}

	return result;
}

function fillScriptBundles() {
	var bundledInputs = new Set();
	// User defined bundles
	for (var k = 0; k < bundleConfig.scripts.length; k++) {
		var scriptBundle = bundleConfig.scripts[k];
		checkBundleItem(scriptBundle);
		scriptEntries[scriptBundle.output] = globby.sync(processInputDefinition(scriptBundle.input), { noext: true });
		scriptBundleOptions[scriptBundle.output] = scriptBundle;
		for (var input of scriptEntries[scriptBundle.output]) bundledInputs.add(path.resolve(input));
	}

	// View scripts
	for (var i = 0; i < viewScripts.length; i++) {
		// Explicit bundles own their inputs; only unbundled page scripts get
		// individual outputs (including standalone files in a bundled folder).
		if (bundledInputs.has(path.resolve(__dirname, viewScripts[i]))) continue;
		var viewScriptName = viewScripts[i].replace('./wwwroot/', '');
		scriptEntries[viewScriptName.replace('.js', '.min.js')] = [path.resolve(__dirname, viewScripts[i])];
	}
}

function fillStyleBundles() {
	// User defined styles
	for (var k = 0; k < bundleConfig.styles.length; k++) {
		var styleBundle = bundleConfig.styles[k];
		checkBundleItem(styleBundle);
		styleEntries[styleBundle.output] = globby.sync(processInputDefinition(styleBundle.input), { noext: true });
	}

	// View styles
	for (var j = 0; j < viewStyles.length; j++) {
		var viewStyleName = viewStyles[j].replace('./wwwroot/', '');

		if (viewStyleName.indexOf('.css') >= 0) {
			styleEntries[viewStyleName.replace('.css', '.min.css')] = [path.resolve(__dirname, 'wwwroot/' + viewStyleName)];
		}
		if (viewStyleName.indexOf('.less') >= 0) {
			styleEntries[viewStyleName.replace('.less', '.min.css')] = [path.resolve(__dirname, 'wwwroot/' + viewStyleName)];
		}
	}
}

function getFileNameFromPath(fullPath) {
	return path.basename(fullPath);
}

function getPathWithoutFileNameFromPath(fullPath) {
	return path.dirname(fullPath);
}

function fillScriptMappings() {
	for (var k = 0; k < bundleConfig.scriptMappings.length; k++) {
		var scriptBundle = bundleConfig.scriptMappings[k];
		var inputFilesToBeCopied = globby.sync(processInputDefinition(scriptBundle.input), { noext: true });
		for (var j = 0; j < inputFilesToBeCopied.length; j++) {
			var outputFileName = path.join(scriptBundle.outputFolder, getFileNameFromPath(inputFilesToBeCopied[j]));
			scriptMappingEntries[outputFileName] = inputFilesToBeCopied[j];
		}
	}
}

function createScriptBundles() {
	var tasks = [];
	for (var script in scriptEntries) {
		tasks.push(
			createScriptBundle(script)
		);
	}

	return tasks;
}

function createScriptPrefix(script) {
	var globals = scriptBundleOptions[script]?.globals || {};
	return Object.keys(globals).map(function (name) {
		var definition = globals[name];
		var generator = require(path.resolve(__dirname, definition.module))[definition.export];
		return 'globalThis[' + JSON.stringify(name) + '] = ' + JSON.stringify(generator(__dirname)) + ';\n';
	}).join('');
}

function createScriptBundle(script) {
	var bundleName = getFileNameFromPath(script);
	var bundlePath = getPathWithoutFileNameFromPath(script);
	var outputPath = path.join(__dirname, 'wwwroot', script);
	// Generated values participate in the same cache key as ordinary inputs.
	var prefix = createScriptPrefix(script);
	var cacheKey = JSON.stringify({
		production: production,
		config: scriptCacheConfig,
		prefix: crypto.createHash('sha256').update(prefix).digest('hex'),
		inputs: scriptEntries[script].map(function (file) { return [file, fileDigest(file)]; })
	});
	var cached = scriptCache[script];
	if (cached && cached.key === cacheKey && fs.existsSync(outputPath) && cached.output === fileDigest(outputPath)) {
		return completedStream();
	}

	var stream = gulp.src(scriptEntries[script]);
	if (prefix) {
		let first = true;
		stream = stream.pipe(new Transform({ objectMode: true, transform(file, encoding, callback) {
			if (first && file.isBuffer()) {
				file.contents = Buffer.concat([Buffer.from(prefix), file.contents]);
				first = false;
			}
			callback(null, file);
		} }));
	}
	if (production && /.js$/.test(script)) {
		stream = stream
			.pipe(uglify());
	}

	var result = stream.pipe(concat(bundleName))
		.pipe(gulp.dest('wwwroot/' + bundlePath));
	result.on('end', function () {
		scriptCache[script] = { key: cacheKey, output: fileDigest(outputPath) };
		fs.mkdirSync(path.dirname(scriptCachePath), { recursive: true });
		fs.writeFileSync(scriptCachePath, JSON.stringify(scriptCache));
	});
	return result;
}

function createScriptMappings() {
	return Object.keys(scriptMappingEntries).map(createScriptMapping);
}

function createScriptMapping(output) {
	var source = scriptMappingEntries[output];
	var destination = path.join(__dirname, 'wwwroot', output);
	// Mappings copy the original bytes, including BOMs and line endings.
	// They never enter the bundle, minification or text conversion pipelines.
	if (fs.existsSync(destination) && fileDigest(source) === fileDigest(destination)) {
		return completedStream();
	}
	return gulp.src(source, { removeBOM: false }).pipe(gulp.dest(path.dirname(destination)));
}

function createStyleBundles() {
	var tasks = [];
	for (var style in styleEntries) {
		tasks.push(
			createStyleBundle(style)
		);
	}

	return tasks;
}

function createStyleBundle(style) {

	var bundleName = getFileNameFromPath(style);
	var bundlePath = getPathWithoutFileNameFromPath(style);

	var options = {
		url: function (asset) {
			if (asset.url.substring(0, 1) === '/') {
				return asset.url;
			}

			var outputFolder = '';

			if (asset.url.match(/\.(png|svg|jpg|gif)$/)) {
				outputFolder = 'dist/img';
			} else if (asset.url.match(/\.(woff|woff2|eot|ttf|otf)[?]{0,1}.*$/)) {
				outputFolder = 'dist/fonts';
			} else {
				return asset.url;
			}

			var fileName = path.basename(asset.absolutePath);
			var outputPath = path.join(__dirname, '/wwwroot/' + outputFolder + '/');

			gulp.src(asset.absolutePath).pipe(gulp.dest(outputPath));

			return '/' + outputFolder + '/' + fileName;
		}
	};

	// 判斷是 less 或 css
	var isLess = style.endsWith('.min.css') && styleEntries[style][0].endsWith('.less');

	var stream = gulp.src(styleEntries[style])
		.pipe(postcss([url(options)]));

	if (isLess) {
		stream = stream.pipe(less({ math: 'parens-division' }));
	}

	if (production) {
		stream = stream.pipe(cleanCss());
	}

	return stream
		.pipe(concat(bundleName))
		.pipe(gulp.dest('wwwroot/' + bundlePath));
}


function findMatchingElements(path, array) {
	var result = [];
	for (var item in array) {
		if (array[item].indexOf(path) >= 0) {
			result[item] = array[item];
		}
	}

	return result;
}


// 等檔案寫完再產生，避免讀到寫入途中的空檔而輸出空白的 bundle。
const watchOptions = { awaitWriteFinish: { stabilityThreshold: 300, pollInterval: 50 } };

function watchScriptEntries() {
	for (const output of Object.keys(scriptMappingEntries)) {
		watch(scriptMappingEntries[output], watchOptions).on('change', function () {
			createScriptMapping(output).resume();
		});
	}
	for (var script in scriptEntries) {
		var watcher = watch(scriptEntries[script], watchOptions);

		watcher.on('change', function (path, stats) {
			console.log(`${path} updated`);

			var changedBundles = findMatchingElements(path, scriptEntries);

			for (var changedBundle in changedBundles) {
				createScriptBundle(changedBundle);
			}

		});
	}
}

function watchStyleEntries() {
	for (var style in styleEntries) {
		var watcher = watch(styleEntries[style], watchOptions);

		watcher.on('change', function (path, stats) {
			console.log(`${path} updated`);

			var changedBundles = findMatchingElements(path, styleEntries);

			for (var changedBundle in changedBundles) {
				createStyleBundle(changedBundle);
			}

		});
	}
}

function build() {

	production = true;

	fillScriptBundles();
	fillStyleBundles();
	fillScriptMappings();

	var scriptTasks = createScriptBundles();
	var styleTasks = createStyleBundles();
	var mappingTasks = createScriptMappings();

	return merge(scriptTasks.concat(styleTasks, mappingTasks));
}

function buildDev() {
	production = false;
	fillScriptBundles();
	fillStyleBundles();
	fillScriptMappings();

	var scriptTasks = createScriptBundles();
	var styleTasks = createStyleBundles();
	var mappingTasks = createScriptMappings();

	watchScriptEntries();
	watchStyleEntries();

	console.log('Bundles are being created, please wait...');

	return merge(scriptTasks.concat(styleTasks, mappingTasks));
}

function checkBundleItem(bundleItem) {
	var definition = processInputDefinition(bundleItem.input);

	for (var i = 0; i < definition.length; i++) {
		var url = definition[i];
		if (typeof url == "undefined" ||
			url.startsWith('!') ||
			url.indexOf('*') >= 0 ||
			url.match(/^[0-9]+$/) != null //only digit
		) {
			continue;
		}

		checkFile(url);
	}
}

function checkFile(path) {
	try {
		if (fs.existsSync(path)) {
			//file exists
		} else {
			console.error("File not found: " + path);
		}
	} catch (err) {
		console.error("File not found: " + path);
	}
}

exports.build = build;
exports.buildDev = buildDev;
