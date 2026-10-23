var Contoso = Contoso || {};
Contoso.Account = {
    onLoad: function (executionContext) {
        var formContext = executionContext.getFormContext();
        formContext.getAttribute("telephone1").setRequiredLevel("required");
    },
    onPhoneChange: function (executionContext) {
        // validate phone { not a brace that counts }
        var value = executionContext.getEventSource().getValue();
        if (value && value.length < 7) { alert("Too short }"); }
    }
};
function legacyHelper(a, b) {
    return a + b;
}
const arrowHelper = (x) => {
    return x * 2;
};
