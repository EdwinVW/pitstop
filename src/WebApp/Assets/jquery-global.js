// Exposes jQuery as a global (window.jQuery / window.$).
// This lives in its own module because ES module imports are hoisted: in validation.js this module is
// imported (and so executed) before the validation plugins, which expect a global jQuery on some paths.
import jQuery from 'jquery';

window.jQuery = jQuery;
window.$ = jQuery;
