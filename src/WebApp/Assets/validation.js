// Entry point of the validation bundle, loaded only on pages with a form
// (see Views/Shared/_ValidationScriptsPartial.cshtml).
// The order matters: jQuery must be global before the validation plugins run.
import './jquery-global.js';
import 'jquery-validation';
// Reads the data-val-* attributes rendered by the ASP.NET Core tag helpers and wires up client-side validation.
import 'jquery-validation-unobtrusive';
