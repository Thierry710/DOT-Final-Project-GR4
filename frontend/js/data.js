/* ===== 1. CONSTANTS (no fake database any more: the real API holds the data) ===== */
// The real batch statuses, as the backend names them.
// Failed is final and can only come from the inspector's grading at Sorting.
const STAGES = ["Harvested","Processed","InTransit","Received","Sorting","Passed","Packed","Stored","Exported","Delivered"];
const FAILED = "Failed";
const STAGE_LABEL = {InTransit:"In transit"};
const stageName = s => STAGE_LABEL[s] || s;

const ROLES = ["admin","producer","inspector","warehouse","client"];
const UNITS = ["kg"];
const VARIETIES = ["Bourbon","Caturra","Catuai","Typica","Arabica","Robusta","Other"];   // fixed list from the API (CoffeeVariety)
const PROCESSING_METHODS = ["Wet","Dry"];

// Moisture window that lets a batch leave for transit. The server enforces it and sends the message to show.
const MOISTURE = {min:9.0, max:12.5};

const day = n => new Date(Date.now() - n*864e5).toISOString().slice(0,10);

// Name and contact details shown on the introduction page. Change them here.
const BRAND = "Coffee Batch Tracker";
const CONTACT = {email:"hello@coffeetracker.coffee", phone:"+250 780740037", place:"Kigali, Rwanda"};
