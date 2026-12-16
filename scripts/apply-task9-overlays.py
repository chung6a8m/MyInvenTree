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

# Category fields must be removed in this single replacement; a second
# replacement of the original hook would fail after the first has applied.
replace("src/forms/PartForms.tsx", "export function partCategoryFields({\n  create\n}: {\n  create?: boolean;\n}): ApiFormFieldSet {\n  const fields: ApiFormFieldSet = useMemo(() => {\n    const fields: ApiFormFieldSet = {\n      parent: {\n        description: t`Parent part category`,\n        required: false\n      },\n      name: {},\n      description: {},\n      default_location: {\n        filters: {\n          structural: false\n        }\n      },\n      default_keywords: {},\n      structural: {},\n      starred: {\n        field_type: 'boolean',\n        label: t`Subscribed`,\n        description: t`Subscribe to notifications for this category`,\n        disabled: false,\n        required: false\n      },\n      icon: {\n        field_type: 'icon'\n      }\n    };\n\n    if (create) {\n      delete fields['starred'];\n    }\n\n    return fields;\n  }, [create]);\n\n  return fields;\n}\n\n", "export function partCategoryFields({\n  create\n}: {\n  create?: boolean;\n}): ApiFormFieldSet {\n  const fields: ApiFormFieldSet = useMemo(() => {\n    const fields: ApiFormFieldSet = {\n      parent: {\n        description: t`Parent part category`,\n        required: false\n      },\n      name: {},\n      description: {},\n      default_location: {\n        filters: {\n          structural: false\n        }\n      },\n      default_keywords: {},\n      structural: {},\n      starred: {\n        field_type: 'boolean',\n        label: t`Subscribed`,\n        description: t`Subscribe to notifications for this category`,\n        disabled: false,\n        required: false\n      },\n      icon: {\n        field_type: 'icon'\n      }\n    };\n\n    delete fields['starred'];\n    delete fields['default_location'];\n\n    return fields;\n  }, [create]);\n\n  return fields;\n}\n\n")

replace("src/pages/part/PartCategoryDetailsPanel.tsx", "model_id: instance?.pk", "model_id: undefined")

replace("src/pages/part/PartCategoryDetailsPanel.tsx", "{ item: instance, fields: left },\n        { item: instance, fields: right },\n        parametersTable", "{ item: instance, fields: left.filter(field => field.name !== 'starred') },\n        { item: instance, fields: right.filter(field => !['parent_default_location', 'default_location'].includes(String(field.name))) }")

replace("src/pages/part/PartCategoryDetailsPanel.tsx", "value_formatter: () => instance?.part_count || '0'", "value_formatter: () => instance?.part_count ?? '—'")

replace("src/components/nav/NavigationDrawer.tsx", "hidden: !user.hasViewPermission(ModelType.part),", "hidden: !user.hasViewPermission(ModelType.part) && !user.hasViewRole(UserRoles.part_category),")

# Task 12 selected Part vertical slice. The pinned source remains untouched.
replace("src/components/forms/ApiForm.tsx", "if (method === 'POST') return path === '/api/part/category/';", "if (method === 'POST') return path === '/api/part/category/' || path === '/api/part/' || path === '/api/company/';")

replace("src/components/forms/ApiForm.tsx", "new RegExp('^/api/part/category/[1-9][0-9]*/$').test(path);", "new RegExp('^/api/(?:part/(?:category/)?|company/)[1-9][0-9]*/$').test(path);")

replace("src/forms/PartForms.tsx", "import { useGlobalSettingsState } from '../states/SettingsStates';", "import { useGlobalSettingsState } from '../states/SettingsStates';\nimport { UserRoles } from '@lib/enums/Roles';\nimport { useUserState } from '../states/UserState';")

replace("src/forms/PartForms.tsx", "  const globalSettings = useGlobalSettingsState();", "  const globalSettings = useGlobalSettingsState();\n  const canViewCategory = useUserState().hasViewRole(UserRoles.part_category);")

replace("src/forms/PartForms.tsx", "    return fields;\n  }, [\n    partId,", "    // Task 12 opens only persisted scalar fields and the approved Category link.\n    // Omission of copy_category_parameters means false on the target.\n    const selected = ['name', 'IPN', 'description', 'revision', 'keywords', 'units', 'link',\n      'component', 'assembly', 'is_template', 'testable', 'trackable', 'purchaseable',\n      'salable', 'virtual', 'consumable', 'minimum_stock', 'maximum_stock',\n      'default_expiry', 'active', 'locked'];\n    if (canViewCategory) selected.push('category');\n    return Object.fromEntries(Object.entries(fields).filter(([key]) => selected.includes(key)));\n  }, [\n    canViewCategory,\n    partId,")

replace("src/tables/part/PartTable.tsx", "import { t } from '@lingui/core/macro';", "import { t } from '@lingui/core/macro';\nimport { Button } from '@mantine/core';\nimport { useQuery } from '@tanstack/react-query';\nimport { useApi } from '../../contexts/ApiContext';")

replace("src/tables/part/PartTable.tsx", "  defaultPartData\n}: Readonly<{", "  defaultPartData,\n  allowCreate = true\n}: Readonly<{")

replace("src/tables/part/PartTable.tsx", "  defaultPartData?: any;\n}>) {", "  defaultPartData?: any;\n  allowCreate?: boolean;\n}>) {")

replace("src/tables/part/PartTable.tsx", "  const tableColumns = useMemo(() => partTableColumns(), []);\n\n  const tableFilters = useMemo(() => PartTableFilters(), []);\n\n  const table = useTable(tableName ?? 'part-list', {\n    initialFilters: [\n      {\n        name: 'active',\n        value: 'true'\n      }\n    ]\n  });\n  const user = useUserState();\n  const globalSettings = useGlobalSettingsState();\n  const refreshRef = useRef<() => void>(null!);\n\n  useEffect(() => {\n    refreshRef.current = table.refreshTable;\n  }, [table.refreshTable]);\n\n  const initialPartData = useMemo(() => {\n    return defaultPartData ?? props?.params ?? {};\n  }, [defaultPartData, props?.params]);\n\n  const [selectedPart, setSelectedPart] = useState<any>({});\n\n  const editPart = useEditApiFormModal({\n    url: ApiEndpoints.part_list,\n    pk: selectedPart.pk,\n    title: t`Edit Part`,\n    fields: usePartFields({ create: false }),\n    onFormSuccess: table.refreshTable\n  });\n\n  const createPartFields = usePartFields({ create: true });\n\n  const duplicatePartFields: ApiFormFieldSet = useMemo(() => {\n    return {\n      ...createPartFields,\n      duplicate: DuplicateField({\n        originalId: selectedPart.pk,\n        extraFields: {\n          copy_image: {\n            value: true\n          },\n          copy_bom: {\n            value:\n              selectedPart.assembly && globalSettings.isSet('PART_COPY_BOM'),\n            hidden: !selectedPart.assembly\n          },\n          copy_notes: {\n            value: true\n          },\n          copy_parameters: {\n            value: globalSettings.isSet('PART_COPY_PARAMETERS')\n          },\n          copy_tests: {\n            value: selectedPart.testable,\n            hidden: !selectedPart.testable\n          }\n        }\n      })\n    };\n  }, [createPartFields, globalSettings, selectedPart]);\n\n  const duplicatePart = useCreateApiFormModal({\n    url: ApiEndpoints.part_list,\n    title: t`Add Part`,\n    fields: duplicatePartFields,\n    initialData: {\n      ...selectedPart,\n      active: true,\n      locked: false\n    },\n    follow: false,\n    modelType: ModelType.part,\n    onFormSuccess: table.refreshTable\n  });\n\n  const setCategory = useBulkEditApiFormModal({\n    url: ApiEndpoints.part_list,\n    items: table.selectedIds,\n    title: t`Set Category`,\n    fields: {\n      category: {}\n    },\n    onFormSuccess: table.refreshTable\n  });\n\n  const orderPartsWizard = OrderPartsWizard({ parts: table.selectedRecords });\n\n  const rowActions = useCallback(\n    (record: any): RowAction[] => {\n      const can_edit = user.hasChangePermission(ModelType.part);\n      const can_add = user.hasAddPermission(ModelType.part);\n\n      return [\n        RowEditAction({\n          hidden: !can_edit,\n          onClick: () => {\n            setSelectedPart(record);\n            editPart.open();\n          }\n        }),\n        RowDuplicateAction({\n          hidden: !can_add,\n          onClick: () => {\n            setSelectedPart(record);\n            duplicatePart.open();\n          }\n        })\n      ];\n    },\n    [user, editPart, duplicatePart]\n  );\n\n  const tableActions = useMemo(() => {\n    return [\n      <ActionDropdown\n        tooltip={t`Part Actions`}\n        icon={<InvenTreeIcon icon='part' />}\n        disabled={!table.hasSelectedRecords}\n        position='bottom-start'\n        actions={[\n          {\n            name: t`Set Category`,\n            icon: <InvenTreeIcon icon='category' />,\n            tooltip: t`Set category for selected parts`,\n            hidden: !user.hasChangeRole(UserRoles.part),\n            disabled: !table.hasSelectedRecords,\n            onClick: () => {\n              setCategory.open();\n            }\n          },\n          {\n            name: t`Order Parts`,\n            icon: <IconShoppingCart color='blue' />,\n            tooltip: t`Order selected parts`,\n            hidden: !user.hasAddRole(UserRoles.purchase_order),\n            onClick: () => {\n              orderPartsWizard.openWizard();\n            }\n          }\n        ]}\n      />,\n      <PartCreationMenu\n        key='part-creation-menu'\n        initialData={initialPartData}\n        basePartInstance={basePartInstance}\n        enableImport={enableImport}\n        refreshRef={refreshRef}\n      />\n    ];\n  }, [user, enableImport, table.hasSelectedRecords]);\n\n  return (\n    <>\n      {duplicatePart.modal}\n      {editPart.modal}\n      {setCategory.modal}\n      {orderPartsWizard.wizard}\n      <InvenTreeTable\n        url={apiUrl(ApiEndpoints.part_list)}\n        tableState={table}\n        columns={tableColumns}\n        props={{\n          ...props,\n          enableDownload: true,\n          modelType: ModelType.part,\n          tableFilters: tableFilters,\n          tableActions: tableActions,\n          rowActions: rowActions,\n          enableSelection: true,\n          enableReports: true,\n          enableLabels: true,\n          params: {\n            ...props?.params,\n            category_detail: true,\n            location_detail: true\n          }\n        }}\n      />\n    </>\n  );\n}\n", "  const tableColumns = useMemo(() => {\n    const selected = new Set(['name', 'IPN', 'revision', 'units', 'description',\n      'category_detail', 'assembly', 'virtual', 'consumable', 'link']);\n    return partTableColumns().filter(column => selected.has(column.accessor));\n  }, []);\n  const tableFilters = useMemo(() => {\n    const selected = new Set(['active', 'locked', 'assembly', 'cascade', 'component',\n      'testable', 'trackable', 'has_units', 'has_ipn', 'purchaseable', 'salable',\n      'virtual', 'consumable', 'is_template']);\n    return PartTableFilters().filter(filter => selected.has(filter.name));\n  }, []);\n  const table = useTable('task12-' + (tableName ?? 'part-list'), { initialFilters: [] });\n  const user = useUserState();\n  const api = useApi();\n  const actions = useQuery({\n    queryKey: ['task12-part-collection-actions', user.user?.pk],\n    enabled: user.hasViewRole(UserRoles.part),\n    refetchOnMount: 'always',\n    queryFn: async () => (await api.options(apiUrl(ApiEndpoints.part_list))).data?.actions ?? {}\n  });\n  const createFields = usePartFields({ create: true });\n  const create = useCreateApiFormModal({\n    url: ApiEndpoints.part_list,\n    title: 'Create Part',\n    fields: createFields,\n    initialData: defaultPartData ?? {},\n    follow: false,\n    modelType: ModelType.part,\n    processFormData: (data) => ({ ...data, copy_category_parameters: false }),\n    onFormSuccess: table.refreshTable\n  });\n\n  // Row navigation uses the actual pinned table; exact edit/delete permissions\n  // are fetched from detail OPTIONS on the destination, never inferred here.\n  return <>\n    {create.modal}\n    <InvenTreeTable\n      url={apiUrl(ApiEndpoints.part_list)}\n      tableState={table}\n      columns={tableColumns}\n      props={{\n        ...props,\n        enableDownload: false,\n        enableSelection: false,\n        enableReports: false,\n        enableLabels: false,\n        enableBulkDelete: false,\n        enableSearch: true,\n        modelType: ModelType.part,\n        tableFilters,\n        tableActions: allowCreate && actions.isSuccess && !actions.isFetching && !!actions.data?.POST\n          ? [<Button key='task12-create-part' onClick={create.open}>Create Part</Button>]\n          : [],\n        params: { ...props?.params, category_detail: true, pricing: false }\n      }}\n    />\n  </>;\n}\n")

replace("src/pages/part/PartDetail.tsx", "  Alert,\n  Center,", "  Alert,\n  Button,\n  Center,")

replace("src/pages/part/PartDetail.tsx", "      path_detail: true,\n      tags: true", "      path_detail: true,\n      category_detail: true")

replace("src/pages/part/PartDetail.tsx", "  const editPart = useEditApiFormModal({", "  const task12Actions = useQuery({\n    queryKey: ['task12-part-detail-actions', part?.pk, user.user?.pk],\n    enabled: !!part?.pk && user.hasViewRole(UserRoles.part),\n    refetchOnMount: 'always',\n    queryFn: async () => (await api.options(apiUrl(ApiEndpoints.part_list, part.pk))).data?.actions ?? {}\n  });\n  const canChange = task12Actions.isSuccess && !task12Actions.isFetching && !!task12Actions.data?.PUT;\n  const canDelete = task12Actions.isSuccess && !task12Actions.isFetching && !!task12Actions.data?.DELETE;\n  const editPart = useEditApiFormModal({")

replace("src/pages/part/PartDetail.tsx", "fields: Object.fromEntries(Object.entries(partFields).filter(([key]) => ['name', 'IPN', 'description', 'revision', 'keywords', 'units', 'link', 'component', 'assembly', 'is_template', 'testable', 'trackable', 'purchaseable', 'salable', 'virtual', 'consumable', 'minimum_stock', 'maximum_stock', 'active'].includes(key))),\n    onFormSuccess: refreshInstance", "fields: partFields,\n    onFormSuccess: () => { refreshInstance(); task12Actions.refetch(); }")

replace("src/pages/part/PartDetail.tsx", "return unsupportedActions.filter(() => false); // P1 metadata-only build", "return [\n      ...unsupportedActions.filter(() => false),\n      ...(canChange ? [<Button key='task12-edit' aria-label='task12-edit-part' onClick={editPart.open}>Edit Part</Button>] : []),\n      ...(canDelete ? [<Button key='task12-delete' color='red' aria-label='task12-delete-part' onClick={deletePart.open}>Delete Part</Button>] : [])\n    ];")

replace("src/pages/part/PartDetail.tsx", "}, [id, part, user, stockAdjustActions.menuActions]);", "}, [id, part, user, stockAdjustActions.menuActions, canChange, canDelete]);")

replace("src/pages/part/PartDetail.tsx", "editEnabled={user.hasChangeRole(UserRoles.part)}", "editEnabled={canChange}")

replace("src/pages/part/PartDetail.tsx", "disabled={!user.hasChangeRole(UserRoles.part)}", "disabled={!canChange}")

replace("src/pages/part/PartDetail.tsx", "                            refreshInstance();\n                          });", "                            refreshInstance();\n                            task12Actions.refetch();\n                          });")

replace("src/pages/part/PartDetail.tsx", "      {duplicatePart.modal}\n      {orderPartsWizard.wizard}\n      {findBySerialNumber.modal}\n      {stockAdjustActions.modals.map((modal) => modal.modal)}\n", "")

replace("src/pages/part/PartDetail.tsx", "    changeBatch: false,\n    enabled: true", "    changeBatch: false,\n    enabled: false")

replace("src/pages/part/PartDetailsPanel.tsx", "'keywords', 'link', 'minimum_stock', 'maximum_stock', 'active', 'locked',", "'keywords', 'link', 'category', 'minimum_stock', 'maximum_stock', 'active', 'locked',")

replace("src/pages/part/PartDetailsPanel.tsx", "<TagsList tags={instance.tags} />\n        <p>Only persisted Part fields are displayed. Inventory, related records and pricing are unavailable in P1.</p>", "<p>Only persisted Part fields are displayed. Inventory, related records and pricing are unavailable in Task 12.</p>")

replace("src/pages/part/CategoryDetail.tsx", "      content: <PartCategoryTable parentId={id} allowAdd={!id || canChange} />\n    }\n  ];", "      content: <PartCategoryTable parentId={id} allowAdd={!id || canChange} />\n    },\n    {\n      name: 'parts',\n      label: t`Parts`,\n      icon: <IconCategory />,\n      hidden: !user.hasViewRole(UserRoles.part),\n      content: user.hasViewRole(UserRoles.part) ? <PartListTable\n        tableName={'category-parts-' + (id ?? 'all')}\n        props={{ params: id ? { category: id } : {} }}\n        defaultPartData={id ? { category: Number(id) } : {}}\n        allowCreate={!id || canChange}\n      /> : null\n    }\n  ];")

# Task 13: scoped Parameter panels, not generic upstream mutations.
shutil.copyfile(overlay / "Task13ParameterPanel.tsx", frontend / "src/pages/part/Task13ParameterPanel.tsx")
replace("src/pages/part/PartDetail.tsx", "import { useApi } from '../../contexts/ApiContext';", "import { useApi } from '../../contexts/ApiContext';\nimport Task13ParameterPanel, { task13CanView } from './Task13ParameterPanel';")
replace("src/pages/part/CategoryDetail.tsx", "import { useApi } from '../../contexts/ApiContext';", "import { useApi } from '../../contexts/ApiContext';\nimport Task13ParameterPanel, { task13CanView } from './Task13ParameterPanel';")
replace("src/pages/part/PartDetail.tsx", "            <ParameterTable\n              modelType={ModelType.part}\n              modelId={part?.pk}\n              allowEdit={!lockingEnabled || part?.locked != true}\n            />", "            <Task13ParameterPanel key={part?.pk} kind='value' parentId={part?.pk} />")
replace("src/pages/part/PartDetail.tsx", "panels={partPanels.filter(panel => panel.name === 'details')}", "panels={partPanels.filter(panel => panel.name === 'details' || (panel.name === 'parameters' && task13CanView(user.user, 'value')))}")
replace("src/pages/part/CategoryDetail.tsx", "        allowCreate={!id || canChange}\n      /> : null\n    }\n  ];", "        allowCreate={!id || canChange}\n      /> : null\n    },\n    {\n      name: 'parameter_templates', label: 'Parameter templates', icon: <IconCategory />,\n      hidden: !task13CanView(user.user, 'template'),\n      content: <Task13ParameterPanel kind='template' />\n    },\n    {\n      name: 'category_parameters', label: 'Category parameter defaults', icon: <IconCategory />,\n      hidden: !category?.pk || !task13CanView(user.user, 'assignment'),\n      content: <Task13ParameterPanel key={category?.pk} kind='assignment' parentId={category?.pk} />\n    }\n  ];")
replace("src/forms/PartForms.tsx", "  const canViewCategory = useUserState().hasViewRole(UserRoles.part_category);", "  const user = useUserState();\n  const canViewCategory = user.hasViewRole(UserRoles.part_category);\n  const permissions = user.user?.permissions;\n  const canCopyParameters = !!permissions?.parameter?.includes('view') &&\n    !!permissions?.parameter?.includes('add') &&\n    !!permissions?.parametertemplate?.includes('view') &&\n    !!permissions?.partcategoryparametertemplate?.includes('view') &&\n    user.hasChangeRole(UserRoles.part);")
replace("src/forms/PartForms.tsx", "    if (canViewCategory) selected.push('category');", "    if (canViewCategory) selected.push('category');\n    if (create && canCopyParameters) selected.push('copy_category_parameters');")
replace("src/forms/PartForms.tsx", "    canViewCategory,\n    partId,", "    canViewCategory,\n    canCopyParameters,\n    partId,")
replace("src/tables/part/PartTable.tsx", "processFormData: (data) => ({ ...data, copy_category_parameters: false }),", "processFormData: (data) => ({ ...data, copy_category_parameters: actions.data?.POST?.copy_category_parameters?.read_only === false && data.copy_category_parameters === true }),")


# Task 14: Companies are a first-class P2 resource, independent of Purchasing/Sales.
shutil.copyfile(overlay / "Task14CompanyIndex.tsx", frontend / "src/pages/company/Task14CompanyIndex.tsx")
shutil.copyfile(overlay / "Task14CompanyDetail.tsx", frontend / "src/pages/company/Task14CompanyDetail.tsx")

replace("lib/enums/Roles.tsx", "  bom = 'bom',", "  bom = 'bom',\n  company = 'company',")
replace("lib/enums/Roles.tsx", "    case UserRoles.build:", "    case UserRoles.company:\n      return t`Companies`;\n    case UserRoles.build:")

replace("src/components/nav/NavigationDrawer.tsx",
"""      {
        id: 'parts',
        title: t`Parts`,
        hidden: !user.hasViewPermission(ModelType.part) && !user.hasViewRole(UserRoles.part_category),
        link: '/part',
        icon: 'part'
      },
      {
        id: 'stock',""",
"""      {
        id: 'parts',
        title: t`Parts`,
        hidden: !user.hasViewPermission(ModelType.part) && !user.hasViewRole(UserRoles.part_category),
        link: '/part',
        icon: 'part'
      },
      {
        id: 'companies',
        title: t`Companies`,
        hidden: !user.hasViewPermission(ModelType.company),
        link: '/company/',
        icon: 'group'
      },
      {
        id: 'stock',""")

replace("src/router.tsx",
"lazy(() => import('./pages/company/CompanyDetail'))",
"lazy(() => import('./pages/company/Task14CompanyDetail'))")
replace("src/router.tsx",
"export const CustomerDetail = Loadable(",
"export const CompanyIndex = Loadable(\n  lazy(() => import('./pages/company/Task14CompanyIndex'))\n);\n\nexport const CustomerDetail = Loadable(")
replace("src/router.tsx",
"      <Route path='company/:id/*' element={<CompanyDetail />} />",
"      <Route path='company/' element={<CompanyIndex />} />\n      <Route path='company/:id/*' element={<CompanyDetail />} />")

# Company forms are limited to the persisted P2 scalar contract.
# Keep the unused upstream detail module type-safe; the router uses the scoped Task 14 replacement.
replace("src/pages/company/CompanyDetail.tsx",
"fields: useMemo(() => companyFields({}), []),",
"fields: useMemo(() => companyFields(), []),")
replace("src/pages/company/CompanyDetail.tsx",
"() => companyFields({ duplicateCompanyId: company?.pk }),",
"() => companyFields(),")

replace("src/forms/CompanyForms.tsx",
"""export function companyFields({
  duplicateCompanyId
}: {
  duplicateCompanyId?: number | null;
} = {}): ApiFormFieldSet {
  const fields: ApiFormFieldSet = {
    name: {},
    description: {},
    website: {
      icon: <IconGlobe />
    },
    currency: {
      icon: <IconCurrencyDollar />
    },
    phone: {
      icon: <IconPhone />
    },
    email: {
      icon: <IconAt />
    },
    tags: TagsField({}),
    tax_id: {},
    is_supplier: {},
    is_manufacturer: {},
    is_customer: {},
    is_internal: {},
    active: {},
    duplicate: DuplicateField({
      originalId: duplicateCompanyId,
      extraFields: {
        copy_parameters: {},
        copy_notes: {}
      }
    })
  };

  if (!duplicateCompanyId) {
    delete fields.duplicate;
  }

  return fields;
}""",
"""export function companyFields(): ApiFormFieldSet {
  return {
    name: {},
    description: {},
    website: { icon: <IconGlobe /> },
    link: { icon: <IconLink /> },
    currency: { icon: <IconCurrencyDollar /> },
    phone: { icon: <IconPhone /> },
    email: { icon: <IconAt /> },
    contact: {},
    tax_id: {},
    is_supplier: {},
    is_manufacturer: {},
    is_customer: {},
    is_internal: {},
    active: {}
  };
}""")

# Company list editing is deliberately delegated to per-object OPTIONS on the detail route.
replace("src/tables/company/CompanyTable.tsx",
"import { useCallback, useMemo, useState } from 'react';",
"import { useMemo } from 'react';")
replace("src/tables/company/CompanyTable.tsx",
"import { type RowAction, RowEditAction } from '@lib/components/RowActions';\n","")
replace("src/tables/company/CompanyTable.tsx",
"""import {
  useCreateApiFormModal,
  useEditApiFormModal
} from '../../hooks/UseForm';""",
"""import { useCreateApiFormModal } from '../../hooks/UseForm';""")
replace("src/tables/company/CompanyTable.tsx",
"import { TagsFilter } from '../../components/tables/Filter';\n","")
replace("src/tables/company/CompanyTable.tsx",
"      TagsFilter({ modelType: ModelType.company })\n","")
replace("src/tables/company/CompanyTable.tsx",
"""  const [selectedCompany, setSelectedCompany] = useState<number>(0);

  const editCompany = useEditApiFormModal({
    url: ApiEndpoints.company_list,
    pk: selectedCompany,
    title: t`Edit Company`,
    fields: companyFields(),
    onFormSuccess: (record: any) => table.updateRecord(record)
  });

""","")
replace("src/tables/company/CompanyTable.tsx",
"""  const rowActions = useCallback(
    (record: any): RowAction[] => {
      return [
        RowEditAction({
          hidden:
            !user.hasChangeRole(UserRoles.purchase_order) &&
            !user.hasChangeRole(UserRoles.sales_order),
          onClick: () => {
            setSelectedCompany(record.pk);
            editCompany.open();
          }
        })
      ];
    },
    [user]
  );

""","")
replace("src/tables/company/CompanyTable.tsx",
"""    const can_add =
      user.hasAddRole(UserRoles.purchase_order) ||
      user.hasAddRole(UserRoles.sales_order);""",
"""    const can_add = user.hasAddRole(UserRoles.company);""")
replace("src/tables/company/CompanyTable.tsx",
"      {editCompany.modal}\n","")
replace("src/tables/company/CompanyTable.tsx",
"""          enableDownload: true,
          enableSelection: true,
          enableReports: true,
          rowActions: rowActions""",
"""          enableDownload: false,
          enableSelection: false,
          enableReports: false""")


# Task 15 — sourcing UI overlays and capability gating.
from pathlib import Path as _Task15Path
import re as _Task15Re
import shutil as _Task15Shutil

_TASK15_ROOT = _Task15Path(__file__).resolve().parents[1]
_TASK15_FRONTEND = _TASK15_ROOT / ".upstream" / "inventree" / "src" / "frontend" / "src"
_TASK15_OVERLAYS = _TASK15_ROOT / "src" / "MyInvenTree.Web" / "overlays"

def _task15_copy_overlay(source_name, target_name):
    source = _TASK15_OVERLAYS / source_name
    target = _TASK15_FRONTEND / target_name
    if not source.is_file():
        raise SystemExit(f"Missing Task 15 overlay: {source}")
    target.parent.mkdir(parents=True, exist_ok=True)
    _Task15Shutil.copyfile(source, target)

_task15_copy_overlay("Task15PartSupplierDetail.tsx", "pages/part/PartSupplierDetail.tsx")
_task15_copy_overlay("Task15ManufacturerPartDetail.tsx", "pages/company/ManufacturerPartDetail.tsx")
_task15_copy_overlay("Task15SupplierPartDetail.tsx", "pages/company/SupplierPartDetail.tsx")

def _task15_patch(relative_path, transform):
    path = _TASK15_FRONTEND / relative_path
    if not path.is_file():
        raise SystemExit(f"Task 15 expected upstream source is missing: {path}")
    original = path.read_text(encoding="utf-8")
    updated = transform(original)
    if updated == original:
        raise SystemExit(f"Task 15 overlay did not change {relative_path}; pinned upstream source drifted.")
    path.write_text(updated, encoding="utf-8")

def _task15_table_patch(source, resource):
    model = "manufacturerpart" if resource == "manufacturer" else "supplierpart"
    source = _Task15Re.sub(r"^\s*import\s+.*\bTagsFilter\b.*;\s*\n", "", source, flags=_Task15Re.M)
    source = _Task15Re.sub(r"^\s*<TagsFilter\b[\s\S]*?\/>\s*\n", "", source, flags=_Task15Re.M)
    source = _Task15Re.sub(r"^\s*tags:\s*[^,\n]+,?\s*\n", "", source, flags=_Task15Re.M)
    source = _Task15Re.sub(r"^\s*<NoteColumn\b[^>]*/>\s*\n", "", source, flags=_Task15Re.M)
    source = _Task15Re.sub(r"^\s*import\s+.*\bNoteColumn\b.*;\s*\n", "", source, flags=_Task15Re.M)
    source = _Task15Re.sub(r"^\s*<DecimalColumn\b(?=[^>]*(?:accessor|field)=['\"](?:in_stock|on_order)['\"])[^>]*/>\s*\n", "", source, flags=_Task15Re.M)
    source = _Task15Re.sub(r"^\s*<\w+Column\b(?=[^>]*(?:accessor|field)=['\"](?:available|in_stock|on_order)['\"])[^>]*/>\s*\n", "", source, flags=_Task15Re.M)
    source = _Task15Re.sub(r"^\s*.*(?:has_stock|on_order|in_stock|available).*[,]\s*\n", "", source, flags=_Task15Re.M)
    source = source.replace("user.hasAddRole(UserRoles.purchase_order)", f"user.hasAddPermission(ModelType.{model})")
    source = source.replace("user.hasAddRole(UserRoles.part)", "user.hasViewPermission(ModelType.part)")
    source = source.replace("user.hasViewRole(UserRoles.purchase_order)", f"user.hasViewPermission(ModelType.{model})")

    action_match = _Task15Re.search(r"rowActions\s*=\s*\{\s*\(\s*(\w+)\s*\)\s*=>", source)
    row_name = action_match.group(1) if action_match else "record"
    source = source.replace("user.hasChangeRole(UserRoles.purchase_order)", f"{row_name}.permissions?.change")
    source = source.replace("user.hasDeleteRole(UserRoles.purchase_order)", f"{row_name}.permissions?.delete")
    source = source.replace("user.hasChangeRole(UserRoles.part)", "user.hasChangePermission(ModelType.part)")
    source = source.replace("user.hasDeleteRole(UserRoles.part)", "user.hasDeletePermission(ModelType.part)")

    if "import { ModelType }" not in source:
        source = "import { ModelType } from '@lib/enums/ModelType';\n" + source
    if "UserRoles" not in source:
        source = _Task15Re.sub(r"^\s*import\s+.*\bUserRoles\b.*;\s*\n", "", source, flags=_Task15Re.M)
    if resource == "supplier":
        # SupplierPart has no stock availability, order quantities, notes or price-breaks in Task 15.
        source = _Task15Re.sub(r"^\s*import\s+.*\bDecimalColumn\b.*;\s*\n", "", source, flags=_Task15Re.M) if "DecimalColumn" not in source else source
    return source

_task15_patch("tables/purchasing/ManufacturerPartTable.tsx",
    lambda source: _task15_table_patch(source, "manufacturer"))
_task15_patch("tables/purchasing/SupplierPartTable.tsx",
    lambda source: _task15_table_patch(source, "supplier"))

def _task15_part_detail(source):
    source, hidden_count = _Task15Re.subn(
        r"hidden:\s*!part\.purchaseable\s*\|\|\s*!user\.hasViewRole\(UserRoles\.purchase_order\)",
        "hidden: !part.purchaseable || (!user.hasViewPermission(ModelType.manufacturerpart) && !user.hasViewPermission(ModelType.supplierpart))",
        source)
    # The P1 overlay intentionally keeps only details and parameters. Add the P2 sourcing panel
    # without enabling unrelated purchasing panels.
    pattern = r"partPanels\.filter\(\s*panel\s*=>\s*panel\.name\s*===\s*['\"]details['\"]\s*\|\|\s*\(panel\.name\s*===\s*['\"]parameters['\"]\s*&&\s*task13CanView\(user\.user,\s*['\"]value['\"]\)\)\s*\)"
    replacement = "partPanels.filter(panel => panel.name === 'details' || (panel.name === 'parameters' && task13CanView(user.user, 'value')) || ((panel.name === 'suppliers' || panel.name === 'supplier') && (user.hasViewPermission(ModelType.manufacturerpart) || user.hasViewPermission(ModelType.supplierpart))))"
    source, panel_count = _Task15Re.subn(pattern, replacement, source)
    if hidden_count == 0 and panel_count == 0:
        raise SystemExit("Task 15 could not locate the pinned Part supplier-panel visibility gates.")
    return source

_task15_patch("pages/part/PartDetail.tsx", _task15_part_detail)
