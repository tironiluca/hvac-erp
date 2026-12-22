# Concepts

The ideas behind HVAC ERP, for someone who has just met it: who does what, how a sale moves, how a price with incentives comes about, and what the words mean. Each part links to the page with the details.

- [Companies, stores and people](#companies-stores-and-people)
- [From quote to installation](#from-quote-to-installation)
- [A worked price](#a-worked-price)
- [Glossary](#glossary)

## Companies, stores and people

One installation serves several companies. A company (a **tenant**) has one or more **stores**, and nothing of one company is visible to another. Quotes, repairs and installations belong to a store; clients and the catalogue belong to the company and are shared by its stores.

A person works in a company because its administrator made them a **member**, with one role and with every store or some of them:

| Role | What it can do |
|---|---|
| **Warehouse** | Read everything in its stores and open the documents; change nothing. It is the role of the warehouse module, which is still [planned](ROADMAP.md#19-warehouse-and-purchasing) |
| **Sales** | Also create, edit and delete quotes, repairs and installations, record and void F-Gas movements, and create and edit clients |
| **Admin** | Also delete a client or export their data, and keep the company's settings: members, stores, catalogue, incentive schemes, look, PDF templates, ERP connection and audit log |

A **platform administrator** is a separate thing: they create companies and edit what every company shares, such as the statuses and the look of the login page. It opens no company's data by itself; for that they need a membership like anyone else.

More: [tenancy and access](tenancy-and-access.md).

## From quote to installation

```mermaid
stateDiagram-v2
    direction LR
    [*] --> Draft: New quote
    Draft --> SurveyDone: Mark survey done
    SurveyDone --> Recalled: Recall client
    Recalled --> Confirmed: Confirm quote
    Confirmed --> [*]
```

1. **Draft.** The wizard prices units, work, extras and incentives as you type, and the server works out the final price on save. The quote prints as a PDF.
2. **Survey done.** Somebody has seen the site.
3. **Recalled.** The office has called the client back, with notes on what was said and, if they need time, the day to call again ([follow-ups](features.md#follow-ups)).
4. **Confirmed.** The client said yes.

This is the usual order and not an obligation: a draft can be confirmed at once, and every step is recorded with who took it and when. Which transitions should be refused is [still open](https://github.com/tironiluca/hvac-erp/issues/57).

**Confirming is the point of no return.** From then on the quote's content is locked, it can be scheduled on the [installation calendar](features.md#installation-calendar), and, when the company has an [ERP connection](erp-integration.md), its order is queued for the ERP in the same transaction. To change a confirmed quote, make a **new revision** from it: a new draft with the next number, while the confirmed one stays as it was ([versions, revisions and duplicates](features.md#versions-revisions-and-duplicates)).

After the installation, the work continues as **repairs** and **revisions** (the periodic check of a system), which have statuses, visits, work items and work orders of their own.

## A worked price

Incentives are rows an Admin edits, not code, and each uses one of two calculations. This example has one of each; `QuotePricingServiceTests` checks the same figures.

| Step | Calculation | Amount |
|---|---|---|
| Units at list price | | 2,000 € |
| VAT at 10% | 2,000 × 1.10 | 2,200 € |
| Manual discount, typed as −200 | 2,200 − 200 | **2,000 €**, the final price |

The client also has a **tax deduction** of 100 €: a *quote amount*, in this case only shown and not charged, but flagged to count in the invoice discount.

With the **50% invoice discount** the installer takes half of the invoice off the bill and recovers it as a tax credit, so the invoice covers that cost too:

| Step | Calculation | Amount |
|---|---|---|
| Basis | final price without the manual discount, plus the flagged amount: 2,000 + 200 + 100 | 2,300 € |
| Rate | the basis is not below the 2,000 € threshold: × 1.2 | 2,760 € |
| Invoice total | up to the next 50 € step | **2,800 €** |
| The client pays | 50% | **1,400 €** |

Rates, thresholds, steps and shares are the scheme's own parameters: [incentive schemes](features.md#incentive-schemes).

## Glossary

| Term | Meaning |
|---|---|
| **BTU** | The usual measure of a unit's cooling power |
| **Crew** | Installers who go out together; a row of the installation calendar |
| **Discount ladder** | The successive discounts of a price list, each taken on what the one before left (10% + 5%) |
| **Ducted system** | One indoor unit that feeds several rooms through ducts and outlets |
| **ERP** | The company's main administrative software, which issues the invoices. HVAC ERP sends it confirmed orders |
| **Extra** | Accessory work on a quote with a default price per item, such as a bracket or a core drill |
| **F-Gas** | Fluorinated refrigerants (R32, R410A…). European rules require a record of what is charged, added and recovered: the [register](features.md#f-gas-register) |
| **Hydronic** | A system that heats or cools with water, such as a heat pump for radiators |
| **Incentive scheme** | A tax deduction, fee, invoice discount or warranty offered on a quote |
| **Price list** | Products sold on the same terms: the discount ladder of their list turns the list price into the selling price |
| **Pre-installed wiring** | The pipes and cables are already in the walls. A product can have a price of its own for such a site |
| **Revision** | Two things: *of a quote*, a correction under the same number (`12/1.1`); *among repairs*, the periodic check of a system |
| **Service item** | Work or material with a price: the installation of a mono split, an hour of labour, a kilogram of gas |
| **Split, multi-split** | One outdoor unit with one indoor unit, or with several |
| **Version** | An alternative offer for the same client under the same quote number (`12/2`) |
| **WEEE** | Waste electrical equipment (RAEE in Italy). Taking the old unit back is priced as an incentive scheme |
| **Work order** | The PDF an installer takes to the site |
