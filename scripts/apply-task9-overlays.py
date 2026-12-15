"""Apply the explicit Task 9 P1 scope overlay to a freshly verified Git archive.

Exact-anchor replacements intentionally fail closed when the pinned source changes.
The upstream checkout and original lockfile remain untouched.
"""
import shutil
import sys
from pathlib import Path

frontend = Path(sys.argv[1]).resolve()
overlay = Path(__file__).resolve().parents[1] / "src/MyInvenTree.Web/overlays"

def replace(path, old, new, count=1):
    file = frontend / path
    source = file.read_text(encoding="utf-8")
    if source.count(old) != count:
        raise RuntimeError(f"Unexpected pinned source anchor in {path}")
    file.write_text(source.replace(old, new), encoding="utf-8")

# Only P1's imported bundle uses the overlay; the original router/source remains in
# the archive provenance. Actual app shell/auth/modal/form machinery is unchanged.
shutil.copyfile(overlay / "P1MetadataPage.tsx", frontend / "src/pages/part/P1MetadataPage.tsx")
shutil.copyfile(overlay / "Task11CategoryRoute.tsx", frontend / "src/pages/part/Task11CategoryRoute.tsx")
replace("src/router.tsx", "lazy(() => import('./pages/part/CategoryDetail'))",
        "lazy(() => import('./pages/part/Task11CategoryRoute'))")

form = "src/components/forms/ApiForm.tsx"
# P1's representative label OPTIONS endpoint requires the captured form context
# on the initial request too; the upstream DependentField sends subsequent values.
replace(form, "return api.options(url).then((response: any) => {",
        "return api.options(url, url.split('?')[0].endsWith('/api/label/print/') ? { data: props.initialData } : undefined).then((response: any) => {")
# Only single Category resources can mutate. All other P1 guards remain.
replace(form, "const BULK_OPERATION_TIMEOUT_PER_ITEM = 100;", """const BULK_OPERATION_TIMEOUT_PER_ITEM = 100;
function task11MaySubmit(props: ApiFormProps, url: string): boolean {
  const method = (props.method || 'GET').toUpperCase();
  if (method === 'GET') return true;
  if (props.ignorePermissionCheck) return false;
  const path = url.split('?')[0];
  if (method === 'POST') return path === '/api/part/category/';
  return ['PATCH', 'PUT', 'DELETE'].includes(method) &&
    new RegExp('^/api/part/category/[1-9][0-9]*/$').test(path);
}""")
replace(form, "const submitForm: SubmitHandler<FieldValues> = async (data) => {",
        "const submitForm: SubmitHandler<FieldValues> = async (data) => {\n    if (!task11MaySubmit(props, url)) return; // scoped Task 11")
replace(form, "if (!isLoading && (!props.fetchInitialData || isDirty)) {",
        "if (task11MaySubmit(props, url) && !isLoading && (!props.fetchInitialData || isDirty)) {", count=2)
replace(form, "disabled={isLoading || (props.fetchInitialData && !isDirty)}",
        "disabled={!task11MaySubmit(props, url) || isLoading || (props.fetchInitialData && !isDirty)}")
replace(form, "{props.preFormContent}",
        "{!task11MaySubmit(props, url) && <Alert color='blue'>Metadata preview only. Saving is unavailable in P1.</Alert>}\n                {props.preFormContent}")

# The real PartDetail edit modal is retained. Hide unrelated mutation actions
# (including PrintingActions and their hotkeys) instead of pretending that the
# API supports them. Category, stock and pricing workflows remain outside P1.
part = "src/pages/part/PartDetail.tsx"
replace(part, "  const partActions = useMemo(() => {\n    return [", "  const partActions = useMemo(() => {\n    const unsupportedActions = [")
replace(part, "    ];\n  }, [id, part, user, stockAdjustActions.menuActions]);",
        "    ];\n    return unsupportedActions.filter(() => false); // P1 metadata-only build\n  }, [id, part, user, stockAdjustActions.menuActions]);")

# The upstream details panel substitutes zero for absent stock aggregates.
# No stock value is known in P1, so render only persisted scalar fields and
# never expose unrelated panels or images as editable.
replace(part, "endpoint: ApiEndpoints.bom_validate,\n    pk: id,",
        "endpoint: ApiEndpoints.bom_validate,\n    disabled: true, // P1 has no BOM\n    pk: id,")
replace(part, "endpoint: ApiEndpoints.part_requirements,\n      pk: id,",
        "endpoint: ApiEndpoints.part_requirements,\n      disabled: true, // P1 has no inventory aggregates\n      pk: id,")
replace(part, "modelId: part?.pk\n  });",
        "modelId: undefined // P1 has no attachment/parameter counters\n  });")
replace(part, "            allowImageEdit\n", "            allowImageEdit={false}\n")
replace(part, "badges={badges}", "badges={partRequirementsQuery.isSuccess ? badges : []}")
replace(part, "panels={partPanels}", "panels={partPanels.filter(panel => panel.name === 'details')}")
replace(part, "fields: partFields,",
        "fields: Object.fromEntries(Object.entries(partFields).filter(([key]) => ['name', 'IPN', 'description', 'revision', 'keywords', 'units', 'link', 'component', 'assembly', 'is_template', 'testable', 'trackable', 'purchaseable', 'salable', 'virtual', 'consumable', 'minimum_stock', 'maximum_stock', 'active'].includes(key))),")

details = "src/pages/part/PartDetailsPanel.tsx"
replace(details, "disabled: !instance?.pk,", "disabled: true, // P1 metadata only", count=2)
replace(details, "model_id: instance?.pk\n  });", "model_id: undefined // P1 has no parameters\n  });")
replace(details, "  if (!instance?.pk) return <Skeleton />;",
        """  if (!instance?.pk) return <Skeleton />;
  const scalarFields = new Set(['name', 'IPN', 'description', 'revision', 'units',
    'keywords', 'link', 'minimum_stock', 'maximum_stock', 'active', 'locked',
    'is_template', 'assembly', 'component', 'testable', 'trackable', 'purchaseable',
    'salable', 'virtual', 'consumable', 'creation_date', 'default_expiry']);
  const persistedOnly = (fields: DetailsField[]) =>
    fields.filter(field => typeof field.name === 'string' && scalarFields.has(field.name));""")
replace(details, "{ fields: tr, item: data },\n        { fields: bl, item: data },\n        { fields: br, item: data },",
        "{ fields: persistedOnly(tr), item: instance },\n        { fields: persistedOnly(bl), item: instance },\n        { fields: persistedOnly(br), item: instance },")
replace(details, "<DetailsTable fields={tl} item={data} />", "<DetailsTable fields={persistedOnly(tl)} item={instance} />")
replace(details, "<TagsList tags={instance.tags} />", "<TagsList tags={instance.tags} />\n        <p>Only persisted Part fields are displayed. Inventory, related records and pricing are unavailable in P1.</p>")

# Notifications are not implemented: no pretend zero/unread state or periodic
# requests to an unsupported route. Keep its affordance visibly unavailable.
header = "src/components/nav/Header.tsx"
replace(header, "enabled: isLoggedIn() && visibility === 'visible',",
        "enabled: false, // P1 notification service is unavailable")
replace(header, "onClick={openNotificationDrawer}\n                  variant='transparent'",
        "onClick={openNotificationDrawer}\n                  disabled\n                  variant='transparent'")
replace(header, "label={t\x60Notifications\x60}", "label='Notifications unavailable in P1'")

# Task 11 restores pinned Category components with only approved capabilities.

replace("src/pages/part/CategoryDetail.tsx", "import { LoadingOverlay, Stack } from '@mantine/core';", "import { Button, LoadingOverlay, Stack } from '@mantine/core';\nimport { useQuery } from '@tanstack/react-query';\nimport { apiUrl } from '@lib/functions/Api';\nimport { useApi } from '../../contexts/ApiContext';")

replace("src/pages/part/CategoryDetail.tsx", "  const { instanceInfo } = useInstanceInfo({\n    modelType: ModelType.partcategory,\n    modelId: category?.pk\n  });\n\n  const stockOperationProps: StockOperationProps = useMemo(() => {\n    return {\n      refresh: refreshInstance,\n      filters: {\n        category: category.pk,\n        in_stock: true\n      }\n    };\n  }, [category]);\n\n  const stockAdjustActions = useStockAdjustActions({\n    formProps: stockOperationProps,\n    enabled: true,\n    add: false,\n    remove: false,\n    changeStatus: false,\n    changeBatch: false,\n    delete: false,\n    merge: false,\n    assign: false\n  });\n\n", "  const api = useApi();\n  const actionsQuery = useQuery({\n    queryKey: ['task11-category-actions', category?.pk],\n    enabled: !!category?.pk && user.hasViewRole(UserRoles.part_category),\n    refetchOnMount: 'always',\n    queryFn: async () => (await api.options(apiUrl(ApiEndpoints.category_list, category.pk))).data?.actions ?? {}\n  });\n  const canChange = actionsQuery.isSuccess && !actionsQuery.isFetching && !!actionsQuery.data?.PUT;\n  const canDelete = actionsQuery.isSuccess && !actionsQuery.isFetching && !!actionsQuery.data?.DELETE;\n\n")

replace("src/pages/part/CategoryDetail.tsx", "  const deleteOptions = useMemo(() => {\n    return [\n      {\n        value: 'false',\n        display_name: t`Move items to parent category`\n      },\n      {\n        value: 'true',\n        display_name: t`Delete items`\n      }\n    ];\n  }, []);\n\n  const deleteCategory = useDeleteApiFormModal({\n    url: ApiEndpoints.category_list,\n    pk: id,\n    title: t`Delete Part Category`,\n    fields: {\n      delete_parts: {\n        label: t`Parts Action`,\n        description: t`Action for parts in this category`,\n        choices: deleteOptions,\n        required: true,\n        field_type: 'choice'\n      },\n      delete_child_categories: {\n        label: t`Child Categories Action`,\n        description: t`Action for child categories in this category`,\n        choices: deleteOptions,\n        required: true,\n        field_type: 'choice'\n      }\n    },\n    onFormSuccess: () => {\n      if (category.parent) {\n        navigate(getDetailUrl(ModelType.partcategory, category.parent));\n      } else {\n        navigate('/part/');\n      }\n    }\n  });\n\n  const categoryActions = useMemo(() => {\n    return [\n      <AdminButton\n        key='admin'\n        model={ModelType.partcategory}\n        id={category.pk}\n      />,\n      <StarredToggleButton\n        key='starred_change'\n        instance={category}\n        model={ModelType.partcategory}\n        successFunction={() => {\n          refreshInstance();\n        }}\n      />,\n      stockAdjustActions.dropdown,\n      <OptionsActionDropdown\n        key='category-actions'\n        tooltip={t`Category Actions`}\n        actions={[\n          EditItemAction({\n            hidden: !id || !user.hasChangeRole(UserRoles.part_category),\n            tooltip: t`Edit Part Category`,\n            onClick: () => editCategory.open()\n          }),\n          DeleteItemAction({\n            hidden: !id || !user.hasDeleteRole(UserRoles.part_category),\n            tooltip: t`Delete Part Category`,\n            onClick: () => deleteCategory.open()\n          })\n        ]}\n      />\n    ];\n  }, [id, user, category.pk, category.starred, stockAdjustActions.dropdown]);\n\n  const [partsView, setPartsView] = useLocalStorage<string>({\n    key: 'category-parts-view',\n    defaultValue: 'table'\n  });\n\n  const showHistory = useShowHistoryPanel();\n\n  const panels: PanelType[] = useMemo(\n    () => [\n      {\n        name: 'details',\n        label: t`Category Details`,\n        icon: <IconInfoCircle />,\n        content: <PartCategoryDetailsPanel instance={category} />,\n        hidden: !id || !category?.pk\n      },\n      {\n        name: 'subcategories',\n        label: id ? t`Subcategories` : t`Part Categories`,\n        icon: <IconSitemap />,\n        content: <PartCategoryTable parentId={id} />\n      },\n      SegmentedControlPanel({\n        name: 'parts',\n        label: t`Parts`,\n        icon: <IconCategory />,\n        selection: partsView,\n        onChange: setPartsView,\n        options: [\n          {\n            value: 'table',\n            label: t`Table View`,\n            icon: <IconTable />,\n            content: (\n              <PartListTable\n                props={{\n                  params: {\n                    category: id\n                  }\n                }}\n              />\n            )\n          },\n          {\n            value: 'parametric',\n            label: t`Parametric View`,\n            icon: <IconListDetails />,\n            content: <ParametricPartTable categoryId={id} />\n          }\n        ]\n      }),\n      {\n        name: 'stockitem',\n        label: t`Stock Items`,\n        icon: <IconPackages />,\n        hidden: !id,\n        content: (\n          <StockItemTable\n            params={{\n              category: id\n            }}\n            allowAdd={false}\n            tableName='category-stockitems'\n          />\n        )\n      },\n      ParametersPanel({\n        model_type: ModelType.partcategory,\n        model_id: category?.pk,\n        hidden: !id || !category.pk,\n        parameter_count: instanceInfo.parameter_count\n      }),\n      {\n        name: 'category_parameters',\n        label: t`Parameter Templates`,\n        icon: <IconListCheck />,\n        hidden: !id || !category.pk,\n        content: <PartCategoryTemplateTable categoryId={category?.pk} />\n      },\n      HistoryPanel({\n        model_type: ModelType.partcategory,\n        model_id: category?.pk,\n        // Not shown for the top-level (root) category view\n        visible: showHistory && !!id && !!category?.pk\n      })\n    ],\n    [category, id, partsView, instanceInfo, showHistory]\n  );\n\n", "  const deleteCategory = useDeleteApiFormModal({\n    url: ApiEndpoints.category_list,\n    pk: id,\n    title: 'Delete Part Category',\n    fields: {\n      delete_parts: { hidden: true, value: false },\n      delete_child_categories: { hidden: true, value: false }\n    },\n    processFormData: () => ({ delete_parts: false, delete_child_categories: false }),\n    onFormSuccess: () => {\n      if (category.parent) navigate(getDetailUrl(ModelType.partcategory, category.parent));\n      else navigate('/part/');\n    }\n  });\n\n  const categoryActions = [\n    ...(canChange ? [<Button key='edit' aria-label='task11-edit-category' onClick={editCategory.open}>Edit Part Category</Button>] : []),\n    ...(canDelete ? [<Button key='delete' color='red' aria-label='task11-delete-category' onClick={deleteCategory.open}>Delete Part Category</Button>] : [])\n  ];\n  const panels: PanelType[] = [\n    {\n      name: 'details',\n      label: t`Category Details`,\n      icon: <IconInfoCircle />,\n      content: <PartCategoryDetailsPanel instance={category} />,\n      hidden: !id || !category?.pk\n    },\n    {\n      name: 'subcategories',\n      label: id ? t`Subcategories` : t`Part Categories`,\n      icon: <IconSitemap />,\n      content: <PartCategoryTable parentId={id} allowAdd={!id || canChange} />\n    }\n  ];\n\n")

replace("src/pages/part/CategoryDetail.tsx", "  const defaultPanel = useMemo(() => {\n    if (\n      settings.isSet('DISPLAY_ITEMS_FINAL_LEVEL', true) &&\n      category.pk &&\n      category.subcategories === 0\n    ) {\n      return 'parts';\n    }\n    return undefined;\n  }, [settings, category]);\n\n", "  const defaultPanel = id ? 'details' : 'subcategories';\n\n")

replace("src/pages/part/CategoryDetail.tsx", "      {stockAdjustActions.modals.map((modal) => modal.modal)}\n", "")

replace("src/pages/part/CategoryDetail.tsx", "editEnabled={\n                  !!category?.pk &&\n                  user.hasChangePermission(ModelType.partcategory)\n                }", "editEnabled={!!category?.pk && canChange}")

replace("src/pages/part/CategoryDetail.tsx", "  const settings = useUserSettingsState();\n", "")

replace("src/tables/part/PartCategoryTable.tsx", "export function PartCategoryTable({ parentId }: Readonly<{ parentId?: any }>) {", "export function PartCategoryTable({ parentId, allowAdd = true }: Readonly<{ parentId?: any; allowAdd?: boolean }>) {")

replace("src/tables/part/PartCategoryTable.tsx", ",\n      {\n        name: 'starred',\n        label: t`Subscribed`,\n        description: t`Show categories to which the user is subscribed`\n      }", "")

replace("src/tables/part/PartCategoryTable.tsx", "  const [selectedCategory, setSelectedCategory] = useState<number>(-1);\n\n  const editCategoryFields = partCategoryFields({ create: false });\n\n  const editCategory = useEditApiFormModal({\n    url: ApiEndpoints.category_list,\n    pk: selectedCategory,\n    title: t`Edit Part Category`,\n    fields: editCategoryFields,\n    onFormSuccess: (record: any) => table.updateRecord(record)\n  });\n\n  const setParent = useBulkEditApiFormModal({\n    url: ApiEndpoints.category_list,\n    items: table.selectedIds,\n    title: t`Set Parent Category`,\n    fields: {\n      parent: {}\n    },\n    onFormSuccess: table.refreshTable\n  });\n\n  const tableActions = useMemo(() => {\n    const can_add = user.hasAddRole(UserRoles.part_category);\n    const can_edit = user.hasChangeRole(UserRoles.part_category);\n\n    return [\n      <ActionDropdown\n        tooltip={t`Category Actions`}\n        icon={<InvenTreeIcon icon='category' />}\n        disabled={!table.hasSelectedRecords}\n        actions={[\n          {\n            name: t`Set Parent`,\n            icon: <InvenTreeIcon icon='category' />,\n            tooltip: t`Set parent category for the selected items`,\n            hidden: !can_edit,\n            disabled: !table.hasSelectedRecords,\n            onClick: () => {\n              setParent.open();\n            }\n          }\n        ]}\n      />,\n      <AddItemButton\n        key='add-part-category'\n        tooltip={t`Add Part Category`}\n        onClick={() => newCategory.open()}\n        hidden={!can_add}\n      />\n    ];\n  }, [user, table.hasSelectedRecords]);\n\n  const rowActions = useCallback(\n    (record: any): RowAction[] => {\n      const can_edit = user.hasChangeRole(UserRoles.part_category);\n\n      return [\n        RowEditAction({\n          hidden: !can_edit,\n          onClick: () => {\n            setSelectedCategory(record.pk);\n            editCategory.open();\n          }\n        })\n      ];\n    },\n    [user]\n  );\n\n", "  const tableActions = [\n    <AddItemButton key='add-part-category' tooltip={t`Add Part Category`}\n      onClick={() => newCategory.open()}\n      hidden={!allowAdd || !user.hasAddRole(UserRoles.part_category)} />\n  ];\n\n")

replace("src/tables/part/PartCategoryTable.tsx", "      {editCategory.modal}\n      {setParent.modal}\n", "")

replace("src/tables/part/PartCategoryTable.tsx", "          enableDownload: true,\n          enableSelection: true,", "          enableDownload: false,\n          enableSelection: false,")

replace("src/tables/part/PartCategoryTable.tsx", "          rowActions: rowActions,\n", "")

replace("src/forms/PartForms.tsx", "export function partCategoryFields({\n  create\n}: {\n  create?: boolean;\n}): ApiFormFieldSet {\n  const fields: ApiFormFieldSet = useMemo(() => {\n    const fields: ApiFormFieldSet = {\n      parent: {\n        description: t`Parent part category`,\n        required: false\n      },\n      name: {},\n      description: {},\n      default_location: {\n        filters: {\n          structural: false\n        }\n      },\n      default_keywords: {},\n      structural: {},\n      starred: {\n        field_type: 'boolean',\n        label: t`Subscribed`,\n        description: t`Subscribe to notifications for this category`,\n        disabled: false,\n        required: false\n      },\n      icon: {\n        field_type: 'icon'\n      }\n    };\n\n    if (create) {\n      delete fields['starred'];\n    }\n\n    return fields;\n  }, [create]);\n\n  return fields;\n}\n\n", "export function partCategoryFields({\n  create\n}: {\n  create?: boolean;\n}): ApiFormFieldSet {\n  const fields: ApiFormFieldSet = useMemo(() => {\n    const fields: ApiFormFieldSet = {\n      parent: {\n        description: t`Parent part category`,\n        required: false\n      },\n      name: {},\n      description: {},\n      default_location: {\n        filters: {\n          structural: false\n        }\n      },\n      default_keywords: {},\n      structural: {},\n      starred: {\n        field_type: 'boolean',\n        label: t`Subscribed`,\n        description: t`Subscribe to notifications for this category`,\n        disabled: false,\n        required: false\n      },\n      icon: {\n        field_type: 'icon'\n      }\n    };\n\n    delete fields['starred'];\n    delete fields['default_location'];\n\n    return fields;\n  }, [create]);\n\n  return fields;\n}\n\n")

replace("src/pages/part/PartCategoryDetailsPanel.tsx", "model_id: instance?.pk", "model_id: undefined")

replace("src/pages/part/PartCategoryDetailsPanel.tsx", "{ item: instance, fields: left },\n        { item: instance, fields: right },\n        parametersTable", "{ item: instance, fields: left.filter(field => field.name !== 'starred') },\n        { item: instance, fields: right.filter(field => !['parent_default_location', 'default_location'].includes(String(field.name))) }")

replace("src/pages/part/PartCategoryDetailsPanel.tsx", "value_formatter: () => instance?.part_count || '0'", "value_formatter: () => instance?.part_count ?? '—'")

replace("src/components/nav/NavigationDrawer.tsx", "hidden: !user.hasViewPermission(ModelType.part),", "hidden: !user.hasViewPermission(ModelType.part) && !user.hasViewRole(UserRoles.part_category),")

# Category form definitions are client overrides, not merely server metadata.
# Remove deferred fields explicitly so no stock-location lookup/subscription
# control can be rendered or submitted when their OPTIONS fields are absent.
replace("src/forms/PartForms.tsx", "    if (create) {\n      delete fields['starred'];\n    }\n\n    return fields;\n  }, [create]);", "    delete fields['starred'];\n    delete fields['default_location'];\n\n    return fields;\n  }, [create]);")
