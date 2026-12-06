/* ===== 1. CONSTANTS (no fake database: the real API holds the data) ===== */
// The real batch statuses, as the backend names them.
// Failed is final and can only come from the inspector's grading at Sorting.
const STAGES = ["Harvested","Processed","InTransit","Received","Sorting","Passed","Packed","Stored","Exported","Delivered"];
const FAILED = "Failed";
const STAGE_LABEL = {InTransit:"In transit"};
const stageName = s => STAGE_LABEL[s] || s;

const ROLES = ["admin","producer","inspector","warehouse","client"];
const roleName = r => r ? r[0].toUpperCase() + r.slice(1) : "";
const UNITS = ["kg","t","L","bags","crates","pieces"];                        // BatchRules.Units on the server
const VARIETIES = ["Bourbon","Caturra","Catuai","Typica","Arabica","Robusta","Other"];   // fixed list from the API (CoffeeVariety)
const PROCESSING_METHODS = ["Wet","Dry"];

// Moisture window that lets a batch leave for transit. The server enforces it and sends the message to show.
const MOISTURE = {min:9.0, max:12.5};

// Today (or n days ago) as yyyy-mm-dd in the browser's own time zone, for <input type="date"> limits.
const day = n => { const d = new Date(Date.now() - n * 864e5), p = x => String(x).padStart(2, "0"); return `${d.getFullYear()}-${p(d.getMonth() + 1)}-${p(d.getDate())}`; };

// Name and contact details shown on the introduction page. Change them here.
const BRAND = "Nova Coffee";
const PRODUCT = "Batch Tracker";
const CONTACT = {email:"hello@coffeetracker.coffee", phone:"+250 780740037", place:"Kigali, Rwanda"};

// What happens at each stage, for the introduction page and the batch pages.
const STAGE_TEXT = {
  Harvested:"Picked on the farm and registered against an order.",
  Processed:"Washed or dried; weight and moisture are recorded.",
  InTransit:"On the road to the warehouse. Moisture must be 9.0 to 12.5 %.",
  Received:"Arrived at the warehouse.",
  Sorting:"The inspector is checking the batch.",
  Passed:"Quality check passed.",
  Packed:"Packed for storage.",
  Stored:"On a shelf in a named storage location.",
  Exported:"Left the warehouse for the customer.",
  Delivered:"Arrived. The order moves to completed."
};
